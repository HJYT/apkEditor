package apkeditor.engine;

import java.io.BufferedOutputStream;
import java.io.ByteArrayOutputStream;
import java.io.EOFException;
import java.io.IOException;
import java.io.OutputStream;
import java.io.RandomAccessFile;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.zip.CRC32;
import java.util.zip.Deflater;
import java.util.zip.ZipEntry;

/**
 * Rebuild an APK while keeping each entry's original compression method, and
 * (when zipalign is on) the original STORED data-offset alignment. Unchanged
 * DEFLATE entries are copied as raw compressed bytes so the deflate stream is
 * not recomputed. Alignment is read from the source: a 16K-aligned .so stays
 * 16K, a 4-byte-aligned arsc stays 4, and we do not upgrade or downgrade.
 */
final class ApkZipAlign {
    private static final int LOCAL = 30;
    private static final int CENTRAL = 46;
    private static final int EOCD = 22;
    private static final int SIG_LOCAL = 0x04034b50;
    private static final int SIG_CENTRAL = 0x02014b50;
    private static final int SIG_EOCD = 0x06054b50;
    private static final int SIG_ZIP64_LOC = 0x07064b50;

    record Stats(int stored, int deflated, int soAlign, boolean zipalign) {}

    static Stats rebuild(Path src, Path dst, Map<String, byte[]> replacements, boolean zipalign)
            throws IOException {
        List<Item> items = readItems(src);
        int soAlign = detectSoAlign(items);
        Set<String> seen = new HashSet<>();
        int stored = 0, deflated = 0;

        for (Item it : items) {
            seen.add(it.name);
            byte[] next = replacements == null ? null : replacements.get(it.name);
            if (next == null && replacements != null) {
                next = replacements.get(it.name.replace('\\', '/'));
            }
            if (next != null) applyReplacement(it, next, zipalign);
            if (!zipalign) it.align = 1;
            else if (it.method != ZipEntry.STORED) it.align = 1;
            else if (it.align < 4) it.align = 4;
            if (it.method == ZipEntry.STORED) stored++;
            else deflated++;
        }

        if (replacements != null) {
            for (Map.Entry<String, byte[]> extra : replacements.entrySet()) {
                if (seen.contains(extra.getKey())) continue;
                items.add(newItem(extra.getKey(), extra.getValue(), soAlign, zipalign));
                if (items.get(items.size() - 1).method == ZipEntry.STORED) stored++;
                else deflated++;
            }
        }

        Path tmp = dst.resolveSibling(dst.getFileName().toString() + ".tmp");
        writeZip(src, tmp, items);
        Files.move(tmp, dst, StandardCopyOption.REPLACE_EXISTING);
        System.err.println("apk rebuild  zipalign=" + zipalign
                + "  stored=" + stored
                + "  deflated=" + deflated
                + "  soAlign=" + soAlign);
        return new Stats(stored, deflated, soAlign, zipalign);
    }

    private static void applyReplacement(Item it, byte[] data, boolean zipalign) throws IOException {
        CRC32 crc = new CRC32();
        crc.update(data);
        it.crc = crc.getValue();
        it.usize = data.length;
        boolean store = it.method == ZipEntry.STORED
                || (zipalign && mustStore(it.name));
        if (store) {
            it.method = ZipEntry.STORED;
            it.data = data;
            it.csize = data.length;
            it.versionNeed = 10;
            if (it.align < 4) it.align = 4;
        } else {
            it.method = ZipEntry.DEFLATED;
            it.data = deflate(data);
            it.csize = it.data.length;
            it.versionNeed = 20;
            it.align = 1;
        }
        it.flags &= ~0x8;
    }

    private static Item newItem(String name, byte[] data, int soAlign, boolean zipalign) throws IOException {
        Item it = new Item();
        it.name = name.replace('\\', '/');
        it.nameBytes = it.name.getBytes(StandardCharsets.UTF_8);
        it.commentBytes = new byte[0];
        it.flags = 0x800;
        it.versionMade = 20;
        it.dosTime = 0;
        it.internalAttr = 0;
        it.externalAttr = 0;
        boolean store = mustStore(it.name) || it.name.endsWith(".so");
        it.method = store ? ZipEntry.STORED : ZipEntry.DEFLATED;
        applyReplacement(it, data, zipalign);
        if (it.method == ZipEntry.STORED) {
            it.align = it.name.endsWith(".so") ? Math.max(soAlign, 4096) : 4;
        }
        return it;
    }

    static boolean mustStore(String name) {
        return "AndroidManifest.xml".equals(name) || "resources.arsc".equals(name);
    }

    private static int detectSoAlign(List<Item> items) {
        int max = 0;
        for (Item it : items) {
            if (it.method == ZipEntry.STORED && it.name.endsWith(".so")) {
                max = Math.max(max, it.align);
            }
        }
        return max;
    }

    private static List<Item> readItems(Path apk) throws IOException {
        try (RandomAccessFile raf = new RandomAccessFile(apk.toFile(), "r")) {
            long eocd = findEocd(raf);
            if (eocd >= 20) {
                raf.seek(eocd - 20);
                if (readU32(raf) == SIG_ZIP64_LOC) {
                    throw new IOException("暂不支持 ZIP64 APK");
                }
            }
            raf.seek(eocd + 8);
            int onDisk = readU16(raf);
            int total = readU16(raf);
            if (onDisk == 0xFFFF || total == 0xFFFF) throw new IOException("暂不支持 ZIP64 APK");
            long cdSize = readU32(raf);
            long cdOff = readU32(raf);
            if (cdSize == 0xFFFFFFFFL || cdOff == 0xFFFFFFFFL) throw new IOException("暂不支持 ZIP64 APK");
            if (cdOff + cdSize > eocd) throw new IOException("中央目录越界");

            List<Item> items = new ArrayList<>(total);
            long pos = cdOff;
            for (int i = 0; i < total; i++) {
                raf.seek(pos);
                if (readU32(raf) != SIG_CENTRAL) throw new IOException("中央目录损坏");
                Item it = new Item();
                it.versionMade = readU16(raf);
                it.versionNeed = readU16(raf);
                it.flags = readU16(raf);
                it.method = readU16(raf);
                it.dosTime = readU16(raf) | (readU16(raf) << 16);
                it.crc = readU32(raf);
                it.csize = readU32(raf);
                it.usize = readU32(raf);
                int nameLen = readU16(raf);
                int extraLen = readU16(raf);
                int commentLen = readU16(raf);
                skip(raf, 2);
                it.internalAttr = readU16(raf);
                it.externalAttr = readU32(raf);
                long localOff = readU32(raf);
                if (it.csize == 0xFFFFFFFFL || it.usize == 0xFFFFFFFFL || localOff == 0xFFFFFFFFL) {
                    throw new IOException("暂不支持 ZIP64 APK");
                }
                it.nameBytes = readFully(raf, nameLen);
                skip(raf, extraLen);
                it.commentBytes = readFully(raf, commentLen);
                it.name = new String(it.nameBytes, StandardCharsets.UTF_8).replace('\\', '/');
                pos = raf.getFilePointer();

                if (it.name.endsWith("/")) continue;

                raf.seek(localOff);
                if (readU32(raf) != SIG_LOCAL) throw new IOException("本地头损坏 " + it.name);
                skip(raf, 22);
                int locName = readU16(raf);
                int locExtra = readU16(raf);
                skip(raf, locName);
                long dataOff = raf.getFilePointer() + locExtra;
                it.dataOff = dataOff;
                it.align = it.method == ZipEntry.STORED ? inferAlign(dataOff) : 1;
                it.data = null;
                items.add(it);
            }
            return items;
        }
    }

    private static int inferAlign(long dataOff) {
        for (int a = 16384; a >= 4; a >>= 1) {
            if (dataOff % a == 0) return a;
        }
        return 4;
    }

    private static void writeZip(Path src, Path dst, List<Item> items) throws IOException {
        if (items.size() > 0xFFFF) throw new IOException("条目过多，需要 ZIP64");
        ByteArrayOutputStream central = new ByteArrayOutputStream();
        long offset = 0;
        try (RandomAccessFile raf = new RandomAccessFile(src.toFile(), "r");
             OutputStream out = new BufferedOutputStream(Files.newOutputStream(dst), 1 << 20)) {
            for (Item it : items) {
                long payload = it.data != null ? it.data.length : it.csize;
                if (payload > 0xFFFFFFFFL || it.usize > 0xFFFFFFFFL || offset > 0xFFFFFFFFL) {
                    throw new IOException("APK 过大，需要 ZIP64");
                }
                int extra = 0;
                if (it.method == ZipEntry.STORED && it.align > 1) {
                    int rem = (int) ((offset + LOCAL + it.nameBytes.length) % it.align);
                    extra = rem == 0 ? 0 : it.align - rem;
                    if (extra > 0xFFFF) throw new IOException("对齐填充超过 ZIP extra 上限：" + it.name);
                }
                it.csize = payload;
                writeLocal(out, it, extra);
                out.write(it.nameBytes);
                for (int i = 0; i < extra; i++) out.write(0);
                if (it.data != null) {
                    out.write(it.data);
                } else {
                    copyRange(raf, it.dataOff, payload, out);
                }
                writeCentral(central, it, offset);
                offset += (long) LOCAL + it.nameBytes.length + extra + payload;
            }
            long cdOff = offset;
            out.write(central.toByteArray());
            writeEocd(out, items.size(), central.size(), cdOff);
            out.flush();
        }
    }

    private static void copyRange(RandomAccessFile raf, long off, long len, OutputStream out) throws IOException {
        raf.seek(off);
        byte[] buf = new byte[1 << 20];
        long left = len;
        while (left > 0) {
            int n = raf.read(buf, 0, (int) Math.min(buf.length, left));
            if (n < 0) throw new EOFException();
            out.write(buf, 0, n);
            left -= n;
        }
    }

    private static void writeLocal(OutputStream out, Item it, int extraLen) throws IOException {
        writeU32(out, SIG_LOCAL);
        writeU16(out, it.versionNeed == 0 ? (it.method == ZipEntry.DEFLATED ? 20 : 10) : it.versionNeed);
        writeU16(out, it.flags & ~0x8);
        writeU16(out, it.method);
        writeU16(out, it.dosTime & 0xFFFF);
        writeU16(out, (it.dosTime >>> 16) & 0xFFFF);
        writeU32(out, it.crc);
        writeU32(out, it.csize);
        writeU32(out, it.usize);
        writeU16(out, it.nameBytes.length);
        writeU16(out, extraLen);
    }

    private static void writeCentral(ByteArrayOutputStream out, Item it, long localOff) throws IOException {
        writeU32(out, SIG_CENTRAL);
        writeU16(out, it.versionMade == 0 ? 20 : it.versionMade);
        writeU16(out, it.versionNeed == 0 ? (it.method == ZipEntry.DEFLATED ? 20 : 10) : it.versionNeed);
        writeU16(out, it.flags & ~0x8);
        writeU16(out, it.method);
        writeU16(out, it.dosTime & 0xFFFF);
        writeU16(out, (it.dosTime >>> 16) & 0xFFFF);
        writeU32(out, it.crc);
        writeU32(out, it.csize);
        writeU32(out, it.usize);
        writeU16(out, it.nameBytes.length);
        writeU16(out, 0);
        writeU16(out, it.commentBytes.length);
        writeU16(out, 0);
        writeU16(out, it.internalAttr);
        writeU32(out, it.externalAttr);
        writeU32(out, localOff);
        out.write(it.nameBytes);
        out.write(it.commentBytes);
    }

    private static void writeEocd(OutputStream out, int entries, long cdSize, long cdOff) throws IOException {
        writeU32(out, SIG_EOCD);
        writeU16(out, 0);
        writeU16(out, 0);
        writeU16(out, entries);
        writeU16(out, entries);
        writeU32(out, cdSize);
        writeU32(out, cdOff);
        writeU16(out, 0);
    }

    private static byte[] deflate(byte[] src) throws IOException {
        Deflater def = new Deflater(Deflater.DEFAULT_COMPRESSION, true);
        def.setInput(src);
        def.finish();
        ByteArrayOutputStream bos = new ByteArrayOutputStream(Math.max(32, src.length / 2));
        byte[] buf = new byte[8192];
        while (!def.finished()) {
            int n = def.deflate(buf);
            if (n > 0) bos.write(buf, 0, n);
        }
        def.end();
        return bos.toByteArray();
    }

    private static long findEocd(RandomAccessFile raf) throws IOException {
        long len = raf.length();
        if (len < EOCD) throw new IOException("不是有效的 APK");
        long min = Math.max(0, len - EOCD - 65535);
        for (long i = len - EOCD; i >= min; i--) {
            raf.seek(i);
            if (readU32(raf) != SIG_EOCD) continue;
            raf.seek(i + 20);
            int comment = readU16(raf);
            if (i + EOCD + comment == len) return i;
        }
        throw new IOException("找不到 ZIP 结尾");
    }

    private static void skip(RandomAccessFile raf, int n) throws IOException {
        if (n <= 0) return;
        if (raf.skipBytes(n) != n) throw new EOFException();
    }

    private static byte[] readFully(RandomAccessFile raf, int n) throws IOException {
        if (n < 0) throw new IOException("负数长度");
        byte[] b = new byte[n];
        int off = 0;
        while (off < n) {
            int r = raf.read(b, off, n - off);
            if (r < 0) throw new EOFException();
            off += r;
        }
        return b;
    }

    private static int readU16(RandomAccessFile raf) throws IOException {
        int a = raf.read();
        int b = raf.read();
        if ((a | b) < 0) throw new EOFException();
        return (a) | (b << 8);
    }

    private static long readU32(RandomAccessFile raf) throws IOException {
        long a = raf.read();
        long b = raf.read();
        long c = raf.read();
        long d = raf.read();
        if ((a | b | c | d) < 0) throw new EOFException();
        return a | (b << 8) | (c << 16) | (d << 24);
    }

    private static void writeU16(OutputStream out, int v) throws IOException {
        out.write(v & 0xff);
        out.write((v >>> 8) & 0xff);
    }

    private static void writeU32(OutputStream out, long v) throws IOException {
        out.write((int) (v & 0xff));
        out.write((int) ((v >>> 8) & 0xff));
        out.write((int) ((v >>> 16) & 0xff));
        out.write((int) ((v >>> 24) & 0xff));
    }

    private static final class Item {
        String name = "";
        byte[] nameBytes = new byte[0];
        byte[] commentBytes = new byte[0];
        byte[] data;
        int versionMade;
        int versionNeed;
        int flags;
        int method;
        int dosTime;
        long crc;
        long csize;
        long usize;
        int internalAttr;
        long externalAttr;
        int align = 1;
        long dataOff;
    }

    static void checkStoredAligned(Path apk) throws IOException {
        for (Item it : readItems(apk)) {
            if (it.method != ZipEntry.STORED) continue;
            if (it.dataOff % 4 != 0) {
                throw new IOException(it.name + " 未按 4 字节对齐，dataOff=" + it.dataOff);
            }
            if (it.name.endsWith(".so") && it.align >= 4 && it.dataOff % it.align != 0) {
                throw new IOException(it.name + " 未按原 so 对齐 " + it.align + "，dataOff=" + it.dataOff);
            }
        }
    }

    private ApkZipAlign() {}
}
