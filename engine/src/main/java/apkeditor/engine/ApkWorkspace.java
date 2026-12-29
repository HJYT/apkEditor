package apkeditor.engine;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import net.dongliu.apk.parser.ApkFile;
import net.dongliu.apk.parser.bean.ApkMeta;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

final class ApkWorkspace {
    private Path apk;
    private final List<ApkIo.Entry> entries = new ArrayList<>();
    private final Map<String, DexService> dex = new LinkedHashMap<>();
    private final Map<String, Boolean> dirty = new LinkedHashMap<>();
    private String packageName = "";
    private String versionName = "";
    private String versionCode = "";
    private String label = "";
    private String minSdk = "";
    private String targetSdk = "";
    private String manifestXml = "";
    private Map<String, Integer> manifestAttrIds = new LinkedHashMap<>();
    private byte[] manifestBytes;
    private boolean manifestDirty;
    private boolean rulesModified;

    synchronized void open(Path path) throws Exception {
        close();
        if (path == null || !Files.isRegularFile(path)) throw new IOException("找不到 APK：" + path);
        this.apk = path.toAbsolutePath().normalize();
        entries.clear();
        entries.addAll(ApkIo.list(this.apk));
        try (ApkFile parsed = new ApkFile(this.apk.toFile())) {
            ApkMeta meta = parsed.getApkMeta();
            if (meta != null) {
                packageName = nz(meta.getPackageName());
                versionName = nz(meta.getVersionName());
                versionCode = meta.getVersionCode() == null ? "" : String.valueOf(meta.getVersionCode());
                label = nz(meta.getLabel());
                minSdk = nz(meta.getMinSdkVersion());
                targetSdk = nz(meta.getTargetSdkVersion());
            }
        } catch (Exception e) {
            System.err.println("apk meta: " + e.getMessage());
        }
        for (ApkIo.Entry e : entries) {
            if (!e.dex()) continue;
            DexService svc = DexService.fromBytes(ApkIo.read(this.apk, e.name()));
            dex.put(e.name(), svc);
            dirty.put(e.name(), false);
        }
        if (dex.isEmpty()) throw new IOException("这个 APK 里没有根目录 DEX");
    }

    synchronized JsonObject inspect() {
        requireOpen();
        JsonObject o = new JsonObject();
        o.addProperty("path", apk.toString());
        o.addProperty("fileName", apk.getFileName().toString());
        try {
            o.addProperty("size", Files.size(apk));
        } catch (IOException e) {
            o.addProperty("size", 0);
        }
        o.addProperty("packageName", packageName);
        o.addProperty("versionName", versionName);
        o.addProperty("versionCode", versionCode);
        o.addProperty("label", label);
        o.addProperty("minSdk", minSdk);
        o.addProperty("targetSdk", targetSdk);
        o.addProperty("dirty", isDirty());
        o.addProperty("manifestDirty", manifestDirty);
        JsonArray entryArr = new JsonArray();
        int n = 0;
        for (ApkIo.Entry e : entries) {
            if (n++ >= 8000) break;
            JsonObject je = new JsonObject();
            je.addProperty("name", e.name());
            je.addProperty("size", e.size());
            je.addProperty("dex", e.dex());
            entryArr.add(je);
        }
        o.add("entries", entryArr);
        o.addProperty("entryCount", entries.size());
        JsonArray dexArr = new JsonArray();
        for (Map.Entry<String, DexService> d : dex.entrySet()) {
            JsonObject jd = new JsonObject();
            jd.addProperty("name", d.getKey());
            jd.addProperty("classCount", d.getValue().classCount);
            jd.addProperty("api", d.getValue().api);
            jd.addProperty("version", d.getValue().version);
            jd.addProperty("size", d.getValue().bytes.length);
            jd.addProperty("dirty", Boolean.TRUE.equals(dirty.get(d.getKey())));
            dexArr.add(jd);
        }
        o.add("dexFiles", dexArr);
        return o;
    }

    synchronized JsonObject search(String dexName, String query, String scope, int limit) {
        requireOpen();
        JsonArray arr = new JsonArray();
        List<String> targets = new ArrayList<>();
        if (dexName != null && !dexName.isBlank() && !"全部".equals(dexName) && !"all".equalsIgnoreCase(dexName)) {
            targets.add(resolveDex(dexName));
        } else {
            targets.addAll(dex.keySet());
        }
        int cap = limit <= 0 ? 300 : limit;
        for (String name : targets) {
            if (arr.size() >= cap) break;
            DexService svc = dex.get(name);
            if (svc == null) continue;
            for (DexService.Hit hit : svc.search(name, query, scope, cap - arr.size())) {
                JsonObject je = new JsonObject();
                je.addProperty("kind", hit.kind());
                je.addProperty("dex", hit.dex());
                je.addProperty("type", hit.type());
                je.addProperty("name", hit.name());
                je.addProperty("preview", hit.preview());
                arr.add(je);
            }
        }
        JsonObject o = new JsonObject();
        o.add("hits", arr);
        o.addProperty("count", arr.size());
        o.addProperty("query", query);
        o.addProperty("scope", scope);
        return o;
    }

    synchronized JsonObject classes(String dexName, String query) {
        DexService svc = dex(dexName);
        JsonArray arr = new JsonArray();
        for (String type : svc.classTypes(query)) arr.add(type);
        JsonObject o = new JsonObject();
        o.addProperty("dex", resolveDex(dexName));
        o.add("classes", arr);
        o.addProperty("count", arr.size());
        return o;
    }

    synchronized JsonObject methods(String dexName, String type) {
        DexService svc = dex(dexName);
        String t = DexService.normalizeType(type);
        JsonArray arr = new JsonArray();
        for (DexService.MethodInfo m : svc.methods(t)) {
            JsonObject je = new JsonObject();
            je.addProperty("name", m.name());
            je.addProperty("proto", m.proto());
            je.addProperty("access", m.access());
            je.addProperty("virtual", m.virtual());
            je.addProperty("hasCode", m.hasCode());
            arr.add(je);
        }
        JsonObject o = new JsonObject();
        o.addProperty("dex", resolveDex(dexName));
        o.addProperty("type", t);
        o.add("methods", arr);
        return o;
    }

    synchronized JsonObject smali(String dexName, String type) throws Exception {
        String t = DexService.normalizeType(type);
        String dex = resolveDex(dexName);
        DexService svc = dex(dex);
        JsonObject o = new JsonObject();
        o.addProperty("dex", dex);
        o.addProperty("type", t);
        o.addProperty("pretty", DexService.pretty(t));
        o.addProperty("smali", svc.disassemble(t));
        return o;
    }

    synchronized JsonObject saveSmali(String dexName, String smali) throws Exception {
        String dex = resolveDex(dexName);
        DexService next = dex(dex).saveClass(smali);
        this.dex.put(dex, next);
        this.dirty.put(dex, true);
        JsonObject o = new JsonObject();
        o.addProperty("dex", dex);
        o.addProperty("type", DexService.parseClassType(smali));
        o.addProperty("classCount", next.classCount);
        o.addProperty("dirty", true);
        return o;
    }

    synchronized JsonObject applyRules(JsonArray rules) throws Exception {
        List<RuleApplier.Result> results = RuleApplier.apply(this, rules);
        JsonArray arr = new JsonArray();
        int ok = 0, fail = 0;
        for (RuleApplier.Result r : results) {
            JsonObject je = new JsonObject();
            je.addProperty("id", r.ruleId());
            je.addProperty("name", r.name());
            je.addProperty("ok", r.ok());
            je.addProperty("message", r.message());
            if (r.dex() != null) je.addProperty("dex", r.dex());
            if (r.type() != null) je.addProperty("type", r.type());
            arr.add(je);
            if (r.ok() && r.dex() != null) rulesModified = true;
            if (r.ok()) ok++;
            else fail++;
        }
        JsonObject o = new JsonObject();
        o.add("results", arr);
        o.addProperty("ok", ok);
        o.addProperty("fail", fail);
        o.addProperty("dirty", isDirty());
        return o;
    }

    synchronized JsonObject export(Path out, boolean zipalign, SignService.Config sign) throws Exception {
        requireOpen();
        if (out == null) throw new IOException("没有输出路径");
        Path dest = out.toAbsolutePath().normalize();
        if (dest.equals(apk)) throw new IOException("不要覆盖正在打开的原 APK");
        Map<String, byte[]> replacements = new LinkedHashMap<>();
        for (Map.Entry<String, DexService> d : dex.entrySet()) {
            if (Boolean.TRUE.equals(dirty.get(d.getKey()))) {
                replacements.put(d.getKey(), d.getValue().bytes);
            }
        }
        if (manifestDirty && manifestBytes != null) {
            replacements.put("AndroidManifest.xml", manifestBytes);
        }
        boolean doSign = sign != null;
        if (rulesModified && !doSign)
            throw new IOException("规则修改后需要签名，请在设置中配置证书。");
        if (doSign) SignService.require(sign);
        boolean align = zipalign || doSign;
        Path tmp = doSign ? Files.createTempFile(dest.getParent(), "apkeditor-", ".unsigned.tmp") : null;
        Path built = tmp != null ? tmp : dest;
        try {
            ApkZipAlign.Stats stats = ApkIo.rebuild(apk, built, replacements, align);
            String signer = "";
            if (doSign) signer = SignService.signFile(built, dest, sign);
            JsonObject o = new JsonObject();
            o.addProperty("out", dest.toString());
            o.addProperty("replaced", replacements.size());
            o.addProperty("zipalign", stats.zipalign());
            o.addProperty("stored", stats.stored());
            o.addProperty("deflated", stats.deflated());
            o.addProperty("soAlign", stats.soAlign());
            o.addProperty("signed", doSign);
            if (!signer.isBlank()) o.addProperty("signer", signer);
            return o;
        } finally {
            if (tmp != null) Files.deleteIfExists(tmp);
        }
    }

    synchronized void close() {
        apk = null;
        entries.clear();
        dex.clear();
        dirty.clear();
        rulesModified = false;
        packageName = versionName = versionCode = label = minSdk = targetSdk = "";
        manifestXml = "";
        manifestAttrIds.clear();
        manifestBytes = null;
        manifestDirty = false;
    }

    synchronized JsonObject manifest(boolean reload) throws Exception {
        requireOpen();
        if (!reload && !manifestXml.isBlank()) return manifestPayload();
        byte[] raw = ApkIo.read(apk, "AndroidManifest.xml");
        Axml.Decoded decoded = Axml.decode(raw);
        manifestXml = decoded.xml;
        manifestAttrIds = new LinkedHashMap<>(decoded.attrIds);
        if (reload) {
            manifestBytes = null;
            manifestDirty = false;
        }
        return manifestPayload();
    }

    synchronized JsonObject saveManifest(String xml) throws Exception {
        requireOpen();
        if (xml == null || xml.isBlank()) throw new IllegalArgumentException("清单 XML 为空");
        if (manifestAttrIds.isEmpty() && manifestXml.isBlank()) {
            try {
                Axml.Decoded decoded = Axml.decode(ApkIo.read(apk, "AndroidManifest.xml"));
                manifestAttrIds = new LinkedHashMap<>(decoded.attrIds);
            } catch (Exception e) {
                System.err.println("manifest attr map: " + e.getMessage());
            }
        }
        byte[] encoded = Axml.encode(xml, manifestAttrIds);
        Axml.Decoded check = Axml.decode(encoded);
        manifestBytes = encoded;
        manifestXml = check.xml;
        manifestDirty = true;
        JsonObject o = manifestPayload();
        o.addProperty("size", encoded.length);
        o.addProperty("saved", true);
        return o;
    }

    DexService dex(String dexName) {
        requireOpen();
        String name = resolveDex(dexName);
        DexService svc = dex.get(name);
        if (svc == null) throw new IllegalArgumentException("没有 DEX " + name);
        return svc;
    }

    String findDexForClass(String type, String hint) {
        requireOpen();
        String t = DexService.normalizeType(type);
        if (t.contains("*")) {
            ClassHit hit = findClassGlob(t, hint);
            return hit.dex;
        }
        if (hint != null && !hint.isBlank() && dex.containsKey(hint) && dex.get(hint).findClass(t) != null) {
            return hint;
        }
        for (Map.Entry<String, DexService> e : dex.entrySet()) {
            if (e.getValue().findClass(t) != null) return e.getKey();
        }
        throw new IllegalArgumentException("所有 DEX 里都没有 " + t);
    }

    /** Exact class, or a glob with {@code *}. Several hits → the one with the highest trailing number. */
    ClassHit findClassGlob(String pattern, String hint) {
        requireOpen();
        String glob = DexService.normalizeType(pattern);
        if (!glob.contains("*")) {
            String dex = findDexForClass(glob, hint);
            return new ClassHit(dex, glob);
        }
        Pattern re = globToRegex(glob);
        String bestType = null;
        String bestDex = null;
        int bestNum = Integer.MIN_VALUE;
        for (Map.Entry<String, DexService> e : dex.entrySet()) {
            if (hint != null && !hint.isBlank() && !hint.equals(e.getKey())) continue;
            for (String type : e.getValue().classTypes("")) {
                if (!re.matcher(type).matches()) continue;
                int n = trailingNumber(type);
                if (bestType == null || n > bestNum || (n == bestNum && type.compareTo(bestType) > 0)) {
                    bestType = type;
                    bestDex = e.getKey();
                    bestNum = n;
                }
            }
        }
        if (bestType == null && hint != null && !hint.isBlank()) {
            return findClassGlob(pattern, "");
        }
        if (bestType == null) throw new IllegalArgumentException("所有 DEX 里都没有匹配 " + glob);
        return new ClassHit(bestDex, bestType);
    }

    record ClassHit(String dex, String type) {}

    private static Pattern globToRegex(String glob) {
        StringBuilder sb = new StringBuilder("^");
        int i = 0;
        while (i < glob.length()) {
            int star = glob.indexOf('*', i);
            if (star < 0) {
                sb.append(Pattern.quote(glob.substring(i)));
                break;
            }
            if (star > i) sb.append(Pattern.quote(glob.substring(i, star)));
            sb.append(".*");
            i = star + 1;
        }
        sb.append('$');
        return Pattern.compile(sb.toString());
    }

    private static int trailingNumber(String type) {
        Matcher m = Pattern.compile("(\\d+);$").matcher(type);
        if (!m.find()) return -1;
        try {
            return Integer.parseInt(m.group(1));
        } catch (NumberFormatException e) {
            return -1;
        }
    }

    private String resolveDex(String dexName) {
        requireOpen();
        if (dexName != null && !dexName.isBlank()) {
            if (dex.containsKey(dexName)) return dexName;
            throw new IllegalArgumentException("没有 DEX " + dexName);
        }
        return dex.keySet().iterator().next();
    }

    private JsonObject manifestPayload() {
        JsonObject o = new JsonObject();
        o.addProperty("xml", manifestXml);
        o.addProperty("dirty", manifestDirty);
        o.addProperty("attrCount", manifestAttrIds.size());
        return o;
    }

    private boolean isDirty() {
        if (manifestDirty) return true;
        for (Boolean d : dirty.values()) if (Boolean.TRUE.equals(d)) return true;
        return false;
    }

    private void requireOpen() {
        if (apk == null) throw new IllegalStateException("还没有打开 APK");
    }

    private static String nz(String s) {
        return s == null ? "" : s;
    }
}
