package apkeditor.engine;

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Map;
import java.util.zip.ZipFile;

/** One-off: `java -cp apk-engine.jar apkeditor.engine.AxmlSmoke [apk]`. */
public final class AxmlSmoke {
    public static void main(String[] args) throws Exception {
        String xml = """
                <?xml version="1.0" encoding="utf-8"?>
                <manifest xmlns:android="http://schemas.android.com/apk/res/android" package="a.b.c" android:versionCode="12" android:versionName="1.2">
                  <uses-sdk android:minSdkVersion="21" android:targetSdkVersion="33"/>
                  <uses-permission android:name="android.permission.INTERNET"/>
                  <application android:label="Hi" android:debuggable="true" android:allowBackup="false">
                    <activity android:name=".Main" android:exported="true">
                      <intent-filter>
                        <action android:name="android.intent.action.MAIN"/>
                        <category android:name="android.intent.category.LAUNCHER"/>
                      </intent-filter>
                    </activity>
                  </application>
                </manifest>
                """;
        byte[] bin = Axml.encode(xml, Map.of());
        Axml.Decoded once = Axml.decode(bin);
        if (!once.xml.contains("package=\"a.b.c\"")) throw new AssertionError("package lost\n" + once.xml);
        if (!once.xml.contains("android.permission.INTERNET")) throw new AssertionError("permission lost");
        if (!once.xml.contains("minSdkVersion=\"21\"")) throw new AssertionError("minSdk lost\n" + once.xml);
        if (!once.xml.contains("debuggable=\"true\"")) throw new AssertionError("debuggable lost");
        byte[] again = Axml.encode(once.xml, once.attrIds);
        Axml.Decoded twice = Axml.decode(again);
        if (!twice.xml.contains("package=\"a.b.c\"")) throw new AssertionError("second pass package");
        System.out.println("synthetic ok  " + bin.length + " -> " + again.length + " bytes");

        if (args.length == 0) return;
        Path apk = Path.of(args[0]);
        if (!Files.isRegularFile(apk)) throw new IllegalArgumentException("找不到 APK " + apk);
        byte[] raw;
        try (ZipFile z = new ZipFile(apk.toFile())) {
            var e = z.getEntry("AndroidManifest.xml");
            if (e == null) throw new IllegalArgumentException("没有 AndroidManifest.xml");
            try (var in = z.getInputStream(e)) {
                raw = in.readAllBytes();
            }
        }
        Axml.Decoded d = Axml.decode(raw);
        if (!d.xml.contains("<manifest")) throw new AssertionError("decode failed");
        byte[] encoded = Axml.encode(d.xml, d.attrIds);
        Axml.Decoded round = Axml.decode(encoded);
        int perms = count(d.xml, "<uses-permission");
        int perms2 = count(round.xml, "<uses-permission");
        if (perms != perms2) throw new AssertionError("permission count " + perms + " -> " + perms2);
        System.out.println("apk ok  " + apk.getFileName() + "  xml " + d.xml.length()
                + "  raw " + raw.length + "  encoded " + encoded.length
                + "  attrs " + d.attrIds.size() + "  uses-permission " + perms);
    }

    private static int count(String xml, String token) {
        int n = 0, from = 0;
        while (true) {
            int i = xml.indexOf(token, from);
            if (i < 0) return n;
            n++;
            from = i + token.length();
        }
    }

    private AxmlSmoke() {}
}
