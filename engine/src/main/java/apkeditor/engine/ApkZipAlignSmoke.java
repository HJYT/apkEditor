package apkeditor.engine;

import java.io.FileOutputStream;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Enumeration;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.zip.CRC32;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

/** One-off check: run `java -cp apk-engine.jar apkeditor.engine.ApkZipAlignSmoke`. */
public final class ApkZipAlignSmoke {
    public static void main(String[] args) throws Exception {
        Path dir = Files.createTempDirectory("apk-zipalign-");
        Path src = dir.resolve("src.apk");
        Path aligned = dir.resolve("aligned.apk");
        Path edited = dir.resolve("edited.apk");

        Map<String, byte[]> payloads = new LinkedHashMap<>();
        payloads.put("AndroidManifest.xml", fill(120, 1));
        payloads.put("resources.arsc", fill(800, 2));
        payloads.put("classes.dex", fill(4000, 3));
        payloads.put("res/layout/main.xml", fill(240, 4));
        payloads.put("res/drawable/icon.png", fill(500, 5));
        payloads.put("lib/arm64-v8a/libt.so", fill(4096, 6));
        writeLoose(src, payloads);

        ApkZipAlign.rebuild(src, aligned, Map.of(), true);
        assertMethods(src, aligned);
        ApkZipAlign.checkStoredAligned(aligned);
        assertPayloads(aligned, payloads);

        byte[] newDex = fill(4111, 9);
        ApkZipAlign.rebuild(aligned, edited, Map.of("classes.dex", newDex), true);
        assertMethods(aligned, edited);
        ApkZipAlign.checkStoredAligned(edited);
        payloads.put("classes.dex", newDex);
        assertPayloads(edited, payloads);
        assertSameCompressed(aligned, edited, "res/layout/main.xml");

        System.out.println("ok  " + edited);
    }

    private static void writeLoose(Path apk, Map<String, byte[]> payloads) throws Exception {
        try (ZipOutputStream zos = new ZipOutputStream(new FileOutputStream(apk.toFile()))) {
            for (Map.Entry<String, byte[]> e : payloads.entrySet()) {
                String name = e.getKey();
                byte[] data = e.getValue();
                ZipEntry ze = new ZipEntry(name);
                boolean store = name.equals("AndroidManifest.xml")
                        || name.equals("resources.arsc")
                        || name.endsWith(".so")
                        || name.endsWith(".png");
                if (store) {
                    ze.setMethod(ZipEntry.STORED);
                    ze.setSize(data.length);
                    ze.setCompressedSize(data.length);
                    CRC32 crc = new CRC32();
                    crc.update(data);
                    ze.setCrc(crc.getValue());
                }
                zos.putNextEntry(ze);
                zos.write(data);
                zos.closeEntry();
            }
        }
    }

    private static void assertMethods(Path a, Path b) throws Exception {
        try (ZipFile za = new ZipFile(a.toFile()); ZipFile zb = new ZipFile(b.toFile())) {
            Enumeration<? extends ZipEntry> en = za.entries();
            while (en.hasMoreElements()) {
                ZipEntry ea = en.nextElement();
                if (ea.isDirectory()) continue;
                ZipEntry eb = zb.getEntry(ea.getName());
                if (eb == null) throw new AssertionError("missing " + ea.getName());
                if (ea.getMethod() != eb.getMethod()) {
                    throw new AssertionError(ea.getName() + " method " + ea.getMethod() + " -> " + eb.getMethod());
                }
            }
        }
    }

    private static void assertPayloads(Path apk, Map<String, byte[]> payloads) throws Exception {
        try (ZipFile z = new ZipFile(apk.toFile())) {
            for (Map.Entry<String, byte[]> e : payloads.entrySet()) {
                ZipEntry ze = z.getEntry(e.getKey());
                if (ze == null) throw new AssertionError("missing " + e.getKey());
                byte[] got = z.getInputStream(ze).readAllBytes();
                if (got.length != e.getValue().length) throw new AssertionError(e.getKey() + " size");
                for (int i = 0; i < got.length; i++) {
                    if (got[i] != e.getValue()[i]) throw new AssertionError(e.getKey() + " byte " + i);
                }
            }
        }
    }

    private static void assertSameCompressed(Path a, Path b, String name) throws Exception {
        try (ZipFile za = new ZipFile(a.toFile()); ZipFile zb = new ZipFile(b.toFile())) {
            long ca = za.getEntry(name).getCompressedSize();
            long cb = zb.getEntry(name).getCompressedSize();
            if (ca != cb) throw new AssertionError(name + " compressed size changed " + ca + " -> " + cb);
        }
    }

    private static byte[] fill(int n, int seed) {
        byte[] b = new byte[n];
        for (int i = 0; i < n; i++) b[i] = (byte) ((seed * 31 + i * 7) & 0xFF);
        return b;
    }

    private ApkZipAlignSmoke() {}
}
