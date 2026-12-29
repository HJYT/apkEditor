package apkeditor.engine;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.reandroid.apk.ApkBundle;
import com.reandroid.apk.ApkModule;
import net.dongliu.apk.parser.ApkFile;
import net.dongliu.apk.parser.bean.ApkMeta;
import net.dongliu.apk.parser.bean.IconFace;

import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.FileVisitResult;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.SimpleFileVisitor;
import java.nio.file.StandardCopyOption;
import java.nio.file.attribute.BasicFileAttributes;
import java.util.ArrayList;
import java.util.Enumeration;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.zip.CRC32;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

/**
 * APKS / XAPK / APK conversion. APKS→XAPK writes the common XAPK layout
 * (APKs, manifest.json, optional icon). APKS/XAPK→APK uses ARSCLib merge.
 * APK+OBB packing puts OBB at Android/obb/&lt;package&gt;/.
 * APK→XAPK is not finished yet and is rejected by convert().
 */
final class FormatService {
    private static final Set<String> ABI = Set.of(
            "arm64_v8a", "armeabi_v7a", "armeabi", "x86", "x86_64", "mips", "mips64");
    private static final Set<String> DENSITY = Set.of(
            "ldpi", "mdpi", "tvdpi", "hdpi", "xhdpi", "xxhdpi", "xxxhdpi", "nodpi", "anydpi");

    static JsonObject inspect(Path path) throws Exception {
        requireFile(path);
        String kind = detectKind(path);
        JsonObject o = new JsonObject();
        o.addProperty("path", path.toAbsolutePath().normalize().toString());
        o.addProperty("fileName", path.getFileName().toString());
        o.addProperty("kind", kind);
        o.addProperty("size", Files.size(path));
        if ("apk".equals(kind)) {
            fillFromApk(o, path, path.getFileName().toString());
            JsonArray splits = new JsonArray();
            JsonObject one = new JsonObject();
            one.addProperty("name", path.getFileName().toString());
            one.addProperty("id", "base");
            one.addProperty("size", Files.size(path));
            one.addProperty("base", true);
            splits.add(one);
            o.add("splits", splits);
            o.addProperty("splitCount", 1);
            o.addProperty("hasObb", false);
            o.addProperty("obbCount", 0);
            o.add("obbs", new JsonArray());
            return o;
        }

        List<ZipItem> items = listZip(path);
        List<ZipItem> apks = items.stream().filter(i -> i.apk).toList();
        List<ZipItem> obbs = items.stream().filter(i -> i.obb).toList();
        if (apks.isEmpty()) throw new IOException("里面没有 APK");
        ZipItem base = pickBase(apks);
        Path tmp = Files.createTempDirectory("apkeditor-insp-");
        try {
            Path extracted = tmp.resolve(leaf(base.name));
            extractEntry(path, base.name, extracted);
            fillFromApk(o, extracted, base.name);
        } finally {
            deleteTree(tmp);
        }
        JsonObject xapk = readXapkManifest(path);
        if (xapk != null) overlayXapkMeta(o, xapk);
        JsonArray splits = new JsonArray();
        for (ZipItem apk : apks) {
            JsonObject s = new JsonObject();
            s.addProperty("name", apk.name);
            s.addProperty("id", splitId(apk.name, apk == base));
            s.addProperty("size", apk.size);
            s.addProperty("base", apk == base);
            splits.add(s);
        }
        o.add("splits", splits);
        o.addProperty("splitCount", apks.size());
        o.addProperty("hasObb", !obbs.isEmpty());
        o.addProperty("obbCount", obbs.size());
        JsonArray obbArr = new JsonArray();
        for (ZipItem obb : obbs) {
            JsonObject b = new JsonObject();
            b.addProperty("name", obb.name);
            b.addProperty("size", obb.size);
            obbArr.add(b);
        }
        o.add("obbs", obbArr);
        return o;
    }

    static JsonObject convert(JsonObject req) throws Exception {
        Path src = Path.of(str(req, "path"));
        String outStr = str(req, "out");
        if (outStr.isBlank()) throw new IOException("没有输出路径");
        Path out = Path.of(outStr);
        requireFile(src);
        if (out.getFileName() == null) throw new IOException("没有输出路径");
        String kind = detectKind(src);
        String target = str(req, "to").toLowerCase(Locale.ROOT).trim();
        boolean compress = req.has("compress") && req.get("compress").getAsBoolean();
        SignService.Config sign = SignService.parse(req);
        SignService.require(sign);
        List<Path> extraObbs = extraObbs(req);

        if ("apk".equals(kind) && "xapk".equals(target)) {
            throw new IOException("APK → XAPK 尚未完成");
        }
        if ("apk".equals(kind) && "apks".equals(target)) {
            packLoose(src, extraObbs, target, out, compress, sign);
        } else if ("xapk".equals(target)) {
            if (!"apks".equals(kind) && !"xapk".equals(kind))
                throw new IOException("转 XAPK 需要 .apks（当前是 " + kind + "）");
            packArchive(src, extraObbs, "xapk", out, compress, sign);
        } else if ("apks".equals(target)) {
            if (!"apks".equals(kind) && !"xapk".equals(kind) && !"apk".equals(kind))
                throw new IOException("转 APKS 需要 .apks / .xapk / .apk");
            packArchive(src, extraObbs, "apks", out, compress, sign);
        } else if ("apk".equals(target)) {
            if (!"apks".equals(kind) && !"xapk".equals(kind))
                throw new IOException("合并成 APK 需要 .apks 或 .xapk（当前是 " + kind + "）");
            mergeApk(src, out, sign);
        } else {
            throw new IllegalArgumentException("不支持转到 " + target);
        }
        JsonObject o = new JsonObject();
        o.addProperty("out", out.toAbsolutePath().normalize().toString());
        o.addProperty("kind", target);
        o.addProperty("size", Files.exists(out) ? Files.size(out) : 0);
        o.addProperty("sourceKind", kind);
        o.addProperty("signed", true);
        return o;
    }

    private static String str(JsonObject o, String key) {
        if (o == null || !o.has(key) || o.get(key).isJsonNull()) return "";
        return o.get(key).getAsString();
    }

    private static List<Path> extraObbs(JsonObject req) {
        List<Path> list = new ArrayList<>();
        if (req == null || !req.has("obbs") || !req.get("obbs").isJsonArray()) return list;
        for (var n : req.getAsJsonArray("obbs")) {
            if (n == null || n.isJsonNull() || !n.isJsonPrimitive()) continue;
            String p = n.getAsString();
            if (p != null && !p.isBlank()) list.add(Path.of(p));
        }
        return list;
    }

    private static void packLoose(Path apk, List<Path> extraObbs, String target, Path out,
                                  boolean compress, SignService.Config sign) throws Exception {
        Path tmp = Files.createTempDirectory("apkeditor-loose-");
        try {
            Path copy = tmp.resolve(apk.getFileName().toString());
            Files.copy(apk, copy, StandardCopyOption.REPLACE_EXISTING);
            SignService.signInPlace(copy, sign);
            List<Path> apks = List.of(copy);
            List<Path> obbs = copyObbs(extraObbs, tmp.resolve("obb"));
            writeArchive(target, out, apks, copy, obbs, compress, readIcon(copy));
        } finally {
            deleteTree(tmp);
        }
    }

    private static void packArchive(Path src, List<Path> extraObbs, String target, Path out,
                                    boolean compress, SignService.Config sign) throws Exception {
        Path tmp = Files.createTempDirectory("apkeditor-pack-");
        try {
            List<Path> apks = extractApks(src, tmp.resolve("apk"));
            if (apks.isEmpty()) throw new IOException("里面没有 APK");
            Path base = pickBaseFile(apks);
            for (Path apk : apks) {
                System.err.println("format: signing " + apk.getFileName());
                SignService.signInPlace(apk, sign);
            }
            List<Path> obbs = extractObbs(src, tmp.resolve("obb"));
            for (Path extra : copyObbs(extraObbs, tmp.resolve("obb-extra"))) {
                String leaf = extra.getFileName().toString();
                obbs.removeIf(p -> p.getFileName().toString().equalsIgnoreCase(leaf));
                obbs.add(extra);
            }
            byte[] icon = readZipBytes(src, "icon.png");
            if (icon == null) icon = readIcon(base);
            writeArchive(target, out, apks, base, obbs, compress, icon);
        } finally {
            deleteTree(tmp);
        }
    }

    private static void writeArchive(String target, Path out, List<Path> apks, Path base,
                                     List<Path> obbs, boolean compress, byte[] icon) throws Exception {
        Meta meta = readMeta(base);
        Files.createDirectories(out.getParent());
        if (Files.exists(out)) Files.delete(out);
        try (ZipOutputStream zos = new ZipOutputStream(Files.newOutputStream(out))) {
            if (!compress) zos.setMethod(ZipOutputStream.STORED);
            for (Path apk : apks) {
                String name = "xapk".equals(target)
                        ? xapkApkName(apk, base, meta.packageName)
                        : apk.getFileName().toString();
                writeFile(zos, name, apk, compress);
            }
            for (Path obb : obbs) {
                String name = "Android/obb/" + meta.packageName + "/" + obb.getFileName();
                writeFile(zos, name, obb, compress);
            }
            if ("xapk".equals(target)) {
                if (icon != null && icon.length > 0) writeBytes(zos, "icon.png", icon, compress);
                String manifest = buildManifestJson(meta, apks, base, obbs, icon != null && icon.length > 0);
                writeBytes(zos, "manifest.json", manifest.getBytes(StandardCharsets.UTF_8), compress);
            }
        }
        System.err.println("format: wrote " + target + " " + out);
    }

    private static List<Path> copyObbs(List<Path> extra, Path dir) throws IOException {
        List<Path> out = new ArrayList<>();
        if (extra == null || extra.isEmpty()) return out;
        Files.createDirectories(dir);
        for (Path src : extra) {
            if (src == null || !Files.isRegularFile(src)) continue;
            Path dest = dir.resolve(src.getFileName().toString());
            Files.copy(src, dest, StandardCopyOption.REPLACE_EXISTING);
            out.add(dest);
        }
        return out;
    }

    private static void mergeApk(Path src, Path out, SignService.Config sign) throws Exception {
        Path tmp = Files.createTempDirectory("apkeditor-merge-");
        try {
            List<Path> apks = extractApks(src, tmp.resolve("apk"));
            if (apks.isEmpty()) throw new IOException("里面没有 APK");
            Files.createDirectories(out.getParent());
            Path merged = tmp.resolve("merged.apk");
            if (apks.size() == 1) {
                Files.copy(apks.get(0), merged, StandardCopyOption.REPLACE_EXISTING);
            } else {
                System.err.println("format: merging " + apks.size() + " modules with ARSCLib");
                ApkBundle bundle = new ApkBundle();
                try {
                    for (int i = 0; i < apks.size(); i++) {
                        Path f = apks.get(i);
                        String name = f.getFileName().toString();
                        int dot = name.lastIndexOf('.');
                        if (dot > 0) name = name.substring(0, dot);
                        if (name.isBlank()) name = "module" + i;
                        bundle.addModule(ApkModule.loadApkFile(f.toFile(), name));
                    }
                    ApkModule module = bundle.mergeModules();
                    try {
                        if (module.getAndroidManifest() != null) {
                            var app = module.getAndroidManifest().getApplicationElement();
                            if (app != null) app.removeAttributesWithName("isSplitRequired");
                            module.getAndroidManifest().setExtractNativeLibs(true);
                        }
                    } catch (Exception e) {
                        System.err.println("format: manifest tweak " + e.getMessage());
                    }
                    runCatching(() -> module.refreshManifest());
                    runCatching(() -> module.refreshTable());
                    if (Files.exists(merged)) Files.delete(merged);
                    module.writeApk(merged.toFile());
                } finally {
                    runCatching(bundle::close);
                }
            }
            if (Files.exists(out)) Files.delete(out);
            SignService.signApk(merged, out, sign);
            System.err.println("format: wrote apk " + out);
        } finally {
            deleteTree(tmp);
        }
    }

    private static String buildManifestJson(Meta meta, List<Path> apks, Path base, List<Path> obbs, boolean hasIcon) {
        JsonObject o = new JsonObject();
        o.addProperty("xapk_version", 2);
        o.addProperty("package_name", meta.packageName);
        o.addProperty("name", meta.label.isEmpty() ? meta.packageName : meta.label);
        JsonObject locales = new JsonObject();
        locales.addProperty("en", meta.label.isEmpty() ? meta.packageName : meta.label);
        o.add("locales_name", locales);
        o.addProperty("version_code", meta.versionCode);
        o.addProperty("version_name", meta.versionName);
        if (!meta.minSdk.isEmpty()) o.addProperty("min_sdk_version", meta.minSdk);
        if (!meta.targetSdk.isEmpty()) o.addProperty("target_sdk_version", meta.targetSdk);
        JsonArray perms = new JsonArray();
        for (String p : meta.permissions) perms.add(p);
        o.add("permissions", perms);
        JsonArray configs = new JsonArray();
        JsonArray splitApks = new JsonArray();
        long total = 0;
        for (Path apk : apks) {
            boolean isBase = apk.equals(base);
            String id = splitId(apk.getFileName().toString(), isBase);
            if (!isBase) configs.add(id);
            JsonObject s = new JsonObject();
            s.addProperty("file", xapkApkName(apk, base, meta.packageName));
            s.addProperty("id", id);
            splitApks.add(s);
            try {
                total += Files.size(apk);
            } catch (IOException ignored) {
            }
        }
        for (Path obb : obbs) {
            try {
                total += Files.size(obb);
            } catch (IOException ignored) {
            }
        }
        o.add("split_configs", configs);
        o.addProperty("total_size", total);
        if (hasIcon) o.addProperty("icon", "icon.png");
        o.add("split_apks", splitApks);
        if (!obbs.isEmpty()) {
            JsonArray expansions = new JsonArray();
            for (Path obb : obbs) {
                String path = "Android/obb/" + meta.packageName + "/" + obb.getFileName();
                JsonObject e = new JsonObject();
                e.addProperty("file", path);
                e.addProperty("install_location", "EXTERNAL_STORAGE");
                e.addProperty("install_path", path);
                expansions.add(e);
            }
            o.add("expansions", expansions);
        }
        return o.toString();
    }

    private static String xapkApkName(Path apk, Path base, String packageName) {
        if (apk.equals(base)) return packageName + ".apk";
        String leaf = apk.getFileName().toString();
        String lower = leaf.toLowerCase(Locale.ROOT);
        if (lower.startsWith("split_")) leaf = leaf.substring(6);
        if (lower.startsWith("split-")) leaf = leaf.substring(6);
        return leaf;
    }

    private static String splitId(String name, boolean base) {
        if (base) return "base";
        String leaf = leaf(name);
        if (leaf.toLowerCase(Locale.ROOT).endsWith(".apk")) leaf = leaf.substring(0, leaf.length() - 4);
        if (leaf.startsWith("split_")) leaf = leaf.substring(6);
        if (leaf.startsWith("split-")) leaf = leaf.substring(6);
        int slash = Math.max(leaf.lastIndexOf('/'), leaf.lastIndexOf('\\'));
        if (slash >= 0) leaf = leaf.substring(slash + 1);
        if (leaf.startsWith("base-") && !leaf.equals("base-master")) {
            // bundletool base-arm64_v8a → config.arm64_v8a
            String rest = leaf.substring(5);
            if (ABI.contains(rest.replace('-', '_')) || ABI.contains(rest) || DENSITY.contains(rest))
                return "config." + rest.replace('-', '_');
        }
        return leaf;
    }

    private static String detectKind(Path path) throws IOException {
        String name = path.getFileName().toString().toLowerCase(Locale.ROOT);
        if (name.endsWith(".xapk")) return "xapk";
        if (name.endsWith(".apks") || name.endsWith(".apkm") || name.endsWith(".aspk")) return "apks";
        if (name.endsWith(".apk")) return "apk";
        try (ZipFile z = new ZipFile(path.toFile())) {
            if (z.getEntry("manifest.json") != null) return "xapk";
            if (z.getEntry("toc.pb") != null) return "apks";
        } catch (Exception e) {
            throw new IOException("无法识别文件格式");
        }
        return "apks";
    }

    private static void fillFromApk(JsonObject o, Path apk, String entryName) {
        Meta m = readMeta(apk);
        o.addProperty("packageName", m.packageName);
        o.addProperty("label", m.label);
        o.addProperty("versionName", m.versionName);
        o.addProperty("versionCode", m.versionCode);
        o.addProperty("minSdk", m.minSdk);
        o.addProperty("targetSdk", m.targetSdk);
        o.addProperty("baseName", entryName);
    }

    private static Meta readMeta(Path apk) {
        Meta m = new Meta();
        try (ApkFile parsed = new ApkFile(apk.toFile())) {
            ApkMeta meta = parsed.getApkMeta();
            if (meta != null) {
                m.packageName = nz(meta.getPackageName());
                m.label = nz(meta.getLabel());
                m.versionName = nz(meta.getVersionName());
                m.versionCode = meta.getVersionCode() == null ? "" : String.valueOf(meta.getVersionCode());
                m.minSdk = nz(meta.getMinSdkVersion());
                m.targetSdk = nz(meta.getTargetSdkVersion());
                if (meta.getUsesPermissions() != null) {
                    for (String p : meta.getUsesPermissions()) {
                        if (p != null && !p.isBlank()) m.permissions.add(p);
                    }
                }
            }
        } catch (Exception e) {
            System.err.println("format meta: " + e.getMessage());
        }
        return m;
    }

    private static byte[] readIcon(Path apk) {
        try (ApkFile parsed = new ApkFile(apk.toFile())) {
            IconFace icon = parsed.getIconFile();
            if (icon == null) return null;
            String path = icon.getPath();
            if (path != null && path.toLowerCase(Locale.ROOT).endsWith(".xml")) return null;
            return icon.getData();
        } catch (Exception e) {
            System.err.println("format icon: " + e.getMessage());
        }
        return null;
    }

    private static JsonObject readXapkManifest(Path zip) {
        byte[] raw = readZipBytes(zip, "manifest.json");
        if (raw == null) return null;
        try {
            return JsonParser.parseString(new String(raw, StandardCharsets.UTF_8)).getAsJsonObject();
        } catch (Exception e) {
            return null;
        }
    }

    private static void overlayXapkMeta(JsonObject o, JsonObject xapk) {
        if (xapk.has("package_name")) o.addProperty("packageName", xapk.get("package_name").getAsString());
        if (xapk.has("name")) o.addProperty("label", xapk.get("name").getAsString());
        if (xapk.has("version_name")) o.addProperty("versionName", xapk.get("version_name").getAsString());
        if (xapk.has("version_code")) o.addProperty("versionCode", xapk.get("version_code").getAsString());
        if (xapk.has("min_sdk_version")) o.addProperty("minSdk", xapk.get("min_sdk_version").getAsString());
        if (xapk.has("target_sdk_version")) o.addProperty("targetSdk", xapk.get("target_sdk_version").getAsString());
    }

    private static List<ZipItem> listZip(Path zip) throws IOException {
        List<ZipItem> list = new ArrayList<>();
        try (ZipFile z = new ZipFile(zip.toFile())) {
            Enumeration<? extends ZipEntry> en = z.entries();
            while (en.hasMoreElements()) {
                ZipEntry e = en.nextElement();
                if (e.isDirectory()) continue;
                String name = e.getName().replace('\\', '/');
                String lower = name.toLowerCase(Locale.ROOT);
                boolean apk = lower.endsWith(".apk");
                boolean obb = lower.endsWith(".obb");
                list.add(new ZipItem(name, e.getSize(), apk, obb));
            }
        }
        return list;
    }

    private static List<Path> extractApks(Path zip, Path dir) throws IOException {
        Files.createDirectories(dir);
        List<Path> out = new ArrayList<>();
        int i = 0;
        for (ZipItem item : listZip(zip)) {
            if (!item.apk) continue;
            String leaf = leaf(item.name);
            if (leaf.isBlank()) leaf = "split" + i + ".apk";
            Path dest = dir.resolve(leaf);
            if (Files.exists(dest)) dest = dir.resolve(i + "-" + leaf);
            extractEntry(zip, item.name, dest);
            out.add(dest);
            i++;
        }
        return out;
    }

    private static List<Path> extractObbs(Path zip, Path dir) throws IOException {
        Files.createDirectories(dir);
        List<Path> out = new ArrayList<>();
        for (ZipItem item : listZip(zip)) {
            if (!item.obb) continue;
            Path dest = dir.resolve(leaf(item.name));
            extractEntry(zip, item.name, dest);
            out.add(dest);
        }
        return out;
    }

    private static void extractEntry(Path zip, String name, Path dest) throws IOException {
        try (ZipFile z = new ZipFile(zip.toFile())) {
            ZipEntry e = z.getEntry(name);
            if (e == null) {
                Enumeration<? extends ZipEntry> en = z.entries();
                while (en.hasMoreElements()) {
                    ZipEntry c = en.nextElement();
                    if (c.getName().replace('\\', '/').equals(name)) {
                        e = c;
                        break;
                    }
                }
            }
            if (e == null) throw new IOException("压缩包里没有 " + name);
            Files.createDirectories(dest.getParent());
            try (InputStream in = z.getInputStream(e); OutputStream os = Files.newOutputStream(dest)) {
                in.transferTo(os);
            }
        }
    }

    private static byte[] readZipBytes(Path zip, String name) {
        try (ZipFile z = new ZipFile(zip.toFile())) {
            ZipEntry e = z.getEntry(name);
            if (e == null) return null;
            try (InputStream in = z.getInputStream(e)) {
                return in.readAllBytes();
            }
        } catch (Exception e) {
            return null;
        }
    }

    private static ZipItem pickBase(List<ZipItem> apks) {
        for (ZipItem i : apks) {
            String leaf = leaf(i.name).toLowerCase(Locale.ROOT);
            if (leaf.equals("base.apk") || leaf.contains("base-master")) return i;
        }
        for (ZipItem i : apks) {
            String leaf = leaf(i.name).toLowerCase(Locale.ROOT);
            if (!leaf.startsWith("split") && !leaf.startsWith("config.") && !leaf.contains("config."))
                return i;
        }
        return apks.get(0);
    }

    private static Path pickBaseFile(List<Path> apks) {
        for (Path p : apks) {
            String n = p.getFileName().toString().toLowerCase(Locale.ROOT);
            if (n.equals("base.apk") || n.contains("base-master")) return p;
        }
        for (Path p : apks) {
            String n = p.getFileName().toString().toLowerCase(Locale.ROOT);
            if (!n.startsWith("split") && !n.startsWith("config.")) return p;
        }
        return apks.get(0);
    }

    private static void writeFile(ZipOutputStream zos, String name, Path src, boolean compress) throws IOException {
        ZipEntry e = new ZipEntry(name);
        long size = Files.size(src);
        if (!compress) {
            e.setMethod(ZipEntry.STORED);
            e.setSize(size);
            e.setCompressedSize(size);
            e.setCrc(crc32(src));
        }
        zos.putNextEntry(e);
        Files.copy(src, zos);
        zos.closeEntry();
    }

    private static long crc32(Path src) throws IOException {
        CRC32 crc = new CRC32();
        try (InputStream in = Files.newInputStream(src)) {
            byte[] buf = new byte[1 << 16];
            int n;
            while ((n = in.read(buf)) > 0) crc.update(buf, 0, n);
        }
        return crc.getValue();
    }

    private static void writeBytes(ZipOutputStream zos, String name, byte[] data, boolean compress) throws IOException {
        ZipEntry e = new ZipEntry(name);
        if (!compress) {
            e.setMethod(ZipEntry.STORED);
            e.setSize(data.length);
            e.setCompressedSize(data.length);
            CRC32 crc = new CRC32();
            crc.update(data);
            e.setCrc(crc.getValue());
        }
        zos.putNextEntry(e);
        zos.write(data);
        zos.closeEntry();
    }

    private static void requireFile(Path path) throws IOException {
        if (path == null || !Files.isRegularFile(path)) throw new IOException("找不到文件：" + path);
    }

    private static String leaf(String name) {
        String n = name.replace('\\', '/');
        int i = n.lastIndexOf('/');
        return i < 0 ? n : n.substring(i + 1);
    }

    private static String nz(String s) {
        return s == null ? "" : s;
    }

    private static void runCatching(RunnableEx r) {
        try {
            r.run();
        } catch (Exception e) {
            System.err.println("format: " + e.getMessage());
        }
    }

    private static void deleteTree(Path root) {
        if (root == null || !Files.exists(root)) return;
        try {
            Files.walkFileTree(root, new SimpleFileVisitor<>() {
                @Override
                public FileVisitResult visitFile(Path file, BasicFileAttributes attrs) throws IOException {
                    Files.deleteIfExists(file);
                    return FileVisitResult.CONTINUE;
                }

                @Override
                public FileVisitResult postVisitDirectory(Path dir, IOException exc) throws IOException {
                    Files.deleteIfExists(dir);
                    return FileVisitResult.CONTINUE;
                }
            });
        } catch (Exception ignored) {
        }
    }

    private record ZipItem(String name, long size, boolean apk, boolean obb) {}

    private static final class Meta {
        String packageName = "";
        String label = "";
        String versionName = "";
        String versionCode = "";
        String minSdk = "";
        String targetSdk = "";
        List<String> permissions = new ArrayList<>();
    }

    private interface RunnableEx {
        void run() throws Exception;
    }

    private FormatService() {}
}
