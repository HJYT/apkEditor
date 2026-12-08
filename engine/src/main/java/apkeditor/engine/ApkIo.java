package apkeditor.engine;

import java.io.IOException;
import java.io.InputStream;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Enumeration;
import java.util.List;
import java.util.Map;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;

final class ApkIo {
    record Entry(String name, long size, long compressedSize, boolean dex) {}

    static List<Entry> list(Path apk) throws IOException {
        try (ZipFile z = new ZipFile(apk.toFile())) {
            List<Entry> list = new ArrayList<>();
            Enumeration<? extends ZipEntry> en = z.entries();
            while (en.hasMoreElements()) {
                ZipEntry e = en.nextElement();
                if (e.isDirectory()) continue;
                String name = e.getName().replace('\\', '/');
                boolean dex = name.endsWith(".dex") && !name.contains("/");
                list.add(new Entry(name, e.getSize(), e.getCompressedSize(), dex));
            }
            list.sort((a, b) -> a.name.compareToIgnoreCase(b.name));
            return list;
        }
    }

    static byte[] read(Path apk, String name) throws IOException {
        try (ZipFile z = new ZipFile(apk.toFile())) {
            ZipEntry e = z.getEntry(name);
            if (e == null) throw new IOException("APK 中没有 " + name);
            try (InputStream in = z.getInputStream(e)) {
                return in.readAllBytes();
            }
        }
    }

    static ApkZipAlign.Stats rebuild(Path src, Path dst, Map<String, byte[]> replacements, boolean zipalign)
            throws IOException {
        return ApkZipAlign.rebuild(src, dst, replacements, zipalign);
    }

    static boolean mustStore(String name) {
        return ApkZipAlign.mustStore(name);
    }

    private ApkIo() {}
}
