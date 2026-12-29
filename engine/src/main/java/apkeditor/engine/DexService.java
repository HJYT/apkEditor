package apkeditor.engine;

import com.android.tools.smali.baksmali.Adaptors.ClassDefinition;
import com.android.tools.smali.baksmali.BaksmaliOptions;
import com.android.tools.smali.baksmali.formatter.BaksmaliWriter;
import com.android.tools.smali.dexlib2.DexFileFactory;
import com.android.tools.smali.dexlib2.Opcodes;
import com.android.tools.smali.dexlib2.VersionMap;
import com.android.tools.smali.dexlib2.dexbacked.DexBackedDexFile;
import com.android.tools.smali.dexlib2.iface.ClassDef;
import com.android.tools.smali.dexlib2.iface.Field;
import com.android.tools.smali.dexlib2.iface.Method;
import com.android.tools.smali.dexlib2.writer.io.MemoryDataStore;
import com.android.tools.smali.dexlib2.writer.pool.DexPool;
import com.android.tools.smali.smali.Smali;
import com.android.tools.smali.smali.SmaliOptions;

import java.io.IOException;
import java.io.StringWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.Locale;

final class DexService {
    final byte[] bytes;
    final DexBackedDexFile file;
    final int api;
    final int version;
    final int classCount;

    DexService(byte[] bytes) throws IOException {
        this.bytes = bytes;
        this.version = magicVersion(bytes);
        int mapped = VersionMap.mapDexVersionToApi(version);
        this.api = mapped > 0 ? mapped : 28;
        this.file = load(bytes, api);
        this.classCount = countClasses(file);
    }

    private DexService(byte[] bytes, DexBackedDexFile file, int api, int version, int classCount) {
        this.bytes = bytes;
        this.file = file;
        this.api = api;
        this.version = version;
        this.classCount = classCount;
    }

    static DexService fromBytes(byte[] bytes) throws IOException {
        return new DexService(bytes);
    }

    List<String> classTypes(String query) {
        String q = query == null ? "" : query.trim().toLowerCase(Locale.ROOT);
        List<String> out = new ArrayList<>(classCount);
        for (ClassDef c : file.getClasses()) {
            String type = c.getType();
            if (q.isEmpty() || type.toLowerCase(Locale.ROOT).contains(q)
                    || pretty(type).toLowerCase(Locale.ROOT).contains(q)) {
                out.add(type);
            }
        }
        out.sort(String::compareTo);
        return out;
    }

    ClassDef findClass(String type) {
        String want = normalizeType(type);
        for (ClassDef c : file.getClasses()) {
            if (c.getType().equals(want)) return c;
        }
        return null;
    }

    String disassemble(String type) throws Exception {
        ClassDef c = findClass(type);
        if (c == null) throw new IOException("找不到类 " + type);
        return disassemble(c);
    }

    static String disassemble(ClassDef classDef) throws Exception {
        BaksmaliOptions options = new BaksmaliOptions();
        options.parameterRegisters = true;
        options.localsDirective = true;
        StringWriter sw = new StringWriter(16 * 1024);
        BaksmaliWriter writer = new BaksmaliWriter(sw);
        new ClassDefinition(options, classDef).writeTo(writer);
        writer.close();
        return sw.toString();
    }

    List<MethodInfo> methods(String type) {
        ClassDef c = findClass(type);
        if (c == null) throw new IllegalArgumentException("找不到类 " + type);
        List<MethodInfo> list = new ArrayList<>();
        collectMethods(c.getDirectMethods(), false, list);
        collectMethods(c.getVirtualMethods(), true, list);
        list.sort(Comparator.comparing((MethodInfo m) -> m.name).thenComparing(m -> m.proto));
        return list;
    }

    DexService saveClass(String smali) throws Exception {
        ClassDef assembled = assembleClass(smali, api);
        byte[] merged = merge(file, assembled, api);
        return new DexService(merged, load(merged, api), api, version, countClasses(load(merged, api)));
    }

    private static void collectMethods(Iterable<? extends Method> group, boolean virtual, List<MethodInfo> list) {
        for (Method m : group) {
            StringBuilder proto = new StringBuilder("(");
            for (CharSequence p : m.getParameterTypes()) proto.append(p);
            proto.append(')').append(m.getReturnType());
            list.add(new MethodInfo(
                    m.getName(),
                    proto.toString(),
                    m.getAccessFlags(),
                    virtual,
                    m.getImplementation() != null
            ));
        }
    }

    static ClassDef assembleClass(String smali, int api) throws Exception {
        String type = parseClassType(smali);
        Path tmp = Files.createTempDirectory("apkeditor-smali-");
        try {
            String rel = type.substring(1, type.length() - 1) + ".smali";
            Path file = tmp.resolve(rel.replace('/', tmp.getFileSystem().getSeparator().charAt(0)));
            Files.createDirectories(file.getParent());
            Files.writeString(file, smali, StandardCharsets.UTF_8);
            Path outDex = tmp.resolve("mini.dex");
            SmaliOptions opt = new SmaliOptions();
            opt.outputDexFile = outDex.toString();
            opt.jobs = 1;
            opt.apiLevel = api;
            boolean ok = Smali.assemble(opt, file.toString());
            if (!ok || !Files.exists(outDex)) {
                throw new IOException("smali 汇编失败，请检查语法");
            }
            DexBackedDexFile mini = DexFileFactory.loadDexFile(outDex.toFile(), Opcodes.forApi(api));
            ClassDef found = null;
            for (ClassDef c : mini.getClasses()) {
                if (c.getType().equals(type)) {
                    found = c;
                    break;
                }
                if (found == null) found = c;
            }
            if (found == null) throw new IOException("汇编结果为空");
            return found;
        } finally {
            deleteTree(tmp);
        }
    }

    static byte[] merge(DexBackedDexFile orig, ClassDef replacement, int api) throws IOException {
        DexPool pool = new DexPool(Opcodes.forApi(api));
        String type = replacement.getType();
        boolean replaced = false;
        for (ClassDef c : orig.getClasses()) {
            if (c.getType().equals(type)) {
                pool.internClass(replacement);
                replaced = true;
            } else {
                pool.internClass(c);
            }
        }
        if (!replaced) pool.internClass(replacement);
        MemoryDataStore store = new MemoryDataStore();
        pool.writeTo(store);
        return java.util.Arrays.copyOf(store.getData(), store.getSize());
    }

    static String pretty(String type) {
        String s = normalizeType(type);
        if (s.startsWith("L") && s.endsWith(";")) s = s.substring(1, s.length() - 1);
        return s.replace('/', '.');
    }

    static String normalizeType(String type) {
        if (type == null) return "";
        String s = type.trim();
        if (s.endsWith(".smali")) s = s.substring(0, s.length() - 6);
        if (!s.startsWith("L")) s = "L" + s.replace('.', '/') + ";";
        if (!s.endsWith(";")) s = s + ";";
        return s;
    }

    static String parseClassType(String smali) throws IOException {
        for (String raw : smali.split("\n", 40)) {
            String line = raw.trim();
            if (!line.startsWith(".class")) continue;
            String[] parts = line.split("\\s+");
            for (int i = parts.length - 1; i >= 0; i--) {
                if (parts[i].startsWith("L") && parts[i].endsWith(";")) return parts[i];
            }
        }
        throw new IOException("smali 里没有 .class 声明");
    }

    private static DexBackedDexFile load(byte[] bytes, int api) throws IOException {
        try {
            return new DexBackedDexFile(Opcodes.forApi(api), bytes);
        } catch (NoSuchMethodError | Exception first) {
            return DexBackedDexFile.fromInputStream(Opcodes.forApi(api), new java.io.ByteArrayInputStream(bytes));
        }
    }

    private static int countClasses(DexBackedDexFile file) {
        int n = 0;
        for (ClassDef ignored : file.getClasses()) n++;
        return n;
    }

    private static int magicVersion(byte[] bytes) {
        if (bytes.length < 8) return 35;
        String magic = new String(bytes, 0, 8, StandardCharsets.US_ASCII);
        if (magic.startsWith("dex\n") && magic.length() >= 7) {
            try {
                return Integer.parseInt(magic.substring(4, 7));
            } catch (NumberFormatException ignored) {
                return 35;
            }
        }
        return 35;
    }

    private static void deleteTree(Path root) {
        try {
            Files.walk(root)
                    .sorted(Comparator.reverseOrder())
                    .forEach(p -> {
                        try {
                            Files.deleteIfExists(p);
                        } catch (IOException ignored) {
                        }
                    });
        } catch (IOException ignored) {
        }
    }

    List<Hit> search(String dexName, String query, String scope, int limit) {
        String q = query == null ? "" : query.trim().toLowerCase(Locale.ROOT);
        if (q.isEmpty()) return List.of();
        int cap = limit <= 0 ? 300 : Math.min(limit, 800);
        boolean wantClass = scopeBlankOr(scope, "class", "all", "全部", "类名", "class name");
        boolean wantMethod = scopeBlankOr(scope, "method", "all", "全部", "方法", "method name", "方法名");
        boolean wantField = scopeBlankOr(scope, "field", "all", "全部", "字段", "field name", "字段名");
        boolean wantString = scopeBlankOr(scope, "string", "all", "全部", "字符串");
        List<Hit> hits = new ArrayList<>();
        if (wantClass || wantMethod || wantField) {
            for (ClassDef c : file.getClasses()) {
                if (hits.size() >= cap) break;
                String type = c.getType();
                String pretty = pretty(type);
                if (wantClass && containsIgnoreCase(type, q, pretty)) {
                    hits.add(new Hit("class", dexName, type, simpleName(pretty), pretty));
                }
                if (wantMethod) {
                    addMethodHits(c.getDirectMethods(), dexName, type, pretty, q, cap, hits);
                    addMethodHits(c.getVirtualMethods(), dexName, type, pretty, q, cap, hits);
                }
                if (wantField) {
                    addFieldHits(c.getStaticFields(), dexName, type, pretty, q, cap, hits);
                    addFieldHits(c.getInstanceFields(), dexName, type, pretty, q, cap, hits);
                }
            }
        }
        if (wantString && hits.size() < cap) collectStrings(dexName, q, cap, hits);
        return hits;
    }

    private static boolean containsIgnoreCase(String type, String qLower, String pretty) {
        return type.toLowerCase(Locale.ROOT).contains(qLower)
                || pretty.toLowerCase(Locale.ROOT).contains(qLower);
    }

    private static void addMethodHits(Iterable<? extends Method> group, String dexName, String type, String pretty,
                                      String q, int cap, List<Hit> hits) {
        for (Method m : group) {
            if (hits.size() >= cap) return;
            if (m.getName().toLowerCase(Locale.ROOT).contains(q)) {
                StringBuilder proto = new StringBuilder("(");
                for (CharSequence p : m.getParameterTypes()) proto.append(p);
                proto.append(')').append(m.getReturnType());
                hits.add(new Hit("method", dexName, type, m.getName() + proto, pretty));
            }
        }
    }

    private static void addFieldHits(Iterable<? extends Field> group, String dexName, String type, String pretty,
                                     String q, int cap, List<Hit> hits) {
        for (Field f : group) {
            if (hits.size() >= cap) return;
            if (f.getName().toLowerCase(Locale.ROOT).contains(q)) {
                hits.add(new Hit("field", dexName, type, f.getName() + ":" + f.getType(), pretty));
            }
        }
    }

    private void collectStrings(String dexName, String q, int cap, List<Hit> hits) {
        var section = file.getStringSection();
        int n = section.size();
        for (int i = 0; i < n; i++) {
            if (hits.size() >= cap) return;
            String s = section.get(i);
            if (s == null) continue;
            int len = s.length();
            if (len > 400 || len < 2) continue;
            if (s.toLowerCase(Locale.ROOT).contains(q)) {
                hits.add(new Hit("string", dexName, "", s, s));
            }
        }
    }

    private static boolean scopeBlankOr(String scope, String... names) {
        if (scope == null || scope.isBlank() || "all".equalsIgnoreCase(scope) || "全部".equals(scope)) return true;
        String s = scope.trim().toLowerCase(Locale.ROOT);
        for (String n : names) {
            if (n.equalsIgnoreCase(s) || n.equals(scope)) return true;
        }
        return false;
    }

    private static String simpleName(String pretty) {
        int dot = pretty.lastIndexOf('.');
        return dot < 0 ? pretty : pretty.substring(dot + 1);
    }

    record MethodInfo(String name, String proto, int access, boolean virtual, boolean hasCode) {}

    record Hit(String kind, String dex, String type, String name, String preview) {}
}
