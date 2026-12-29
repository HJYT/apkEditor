package apkeditor.engine;

import com.android.apksig.ApkSigner;
import com.android.apksig.ApkVerifier;
import com.google.gson.JsonObject;

import java.io.InputStream;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.security.KeyStore;
import java.security.PrivateKey;
import java.security.cert.X509Certificate;
import java.util.ArrayList;
import java.util.Enumeration;
import java.util.List;
import java.util.Map;

/** Google apksig v1/v2/v3, same engine as the Play downloader Signer. */
final class SignService {
    record Config(Path keystore, String alias, String storePass, String keyPass,
                  boolean v1, boolean v2, boolean v3) {}

    static Config parse(JsonObject req) {
        if (req == null || !req.has("sign") || !req.get("sign").isJsonObject()) return null;
        JsonObject s = req.getAsJsonObject("sign");
        String ks = str(s, "keystore");
        if (ks.isBlank()) throw new IllegalArgumentException("签名配置缺少 keystore");
        String alias = str(s, "alias");
        String store = str(s, "storePassword");
        String key = str(s, "keyPassword");
        if (key.isBlank()) key = store;
        boolean v1 = !s.has("v1") || s.get("v1").getAsBoolean();
        boolean v2 = !s.has("v2") || s.get("v2").getAsBoolean();
        boolean v3 = !s.has("v3") || s.get("v3").getAsBoolean();
        return new Config(Path.of(ks), alias, store, key, v1, v2, v3);
    }

    static void require(Config cfg) throws Exception {
        if (cfg == null) throw new IllegalArgumentException("转换需要签名配置");
        if (!cfg.v1 && !cfg.v2 && !cfg.v3)
            throw new IllegalArgumentException("请至少启用一种签名方案（V1、V2 或 V3）");
        if (!Files.isRegularFile(cfg.keystore))
            throw new IllegalArgumentException("找不到 keystore：" + cfg.keystore);
    }

    static String validate(Config cfg) throws Exception {
        require(cfg);
        return load(cfg).subject;
    }

    static void signApk(Path src, Path dst, Config cfg) throws Exception {
        require(cfg);
        Path aligned = Files.createTempFile("apkeditor-align-", ".apk");
        Path signed = dst;
        boolean same = src.toAbsolutePath().normalize().equals(dst.toAbsolutePath().normalize());
        if (same) signed = Files.createTempFile("apkeditor-signed-", ".apk");
        try {
            ApkZipAlign.rebuild(src, aligned, Map.of(), true);
            doSign(aligned, signed, cfg);
            if (same) Files.move(signed, dst, StandardCopyOption.REPLACE_EXISTING);
        } finally {
            Files.deleteIfExists(aligned);
            if (same) Files.deleteIfExists(signed);
        }
    }

    /** Sign an APK that is already zipaligned. Used by workspace export. */
    static String signFile(Path src, Path dst, Config cfg) throws Exception {
        require(cfg);
        Path staged = Files.createTempFile(dst.getParent(), "apkeditor-", ".signed.tmp");
        try {
            String identity = doSign(src, staged, cfg);
            var result = new ApkVerifier.Builder(staged.toFile()).build().verify();
            if (!result.isVerified())
                throw new IllegalArgumentException("APK 验签失败，请检查签名方案与最低 SDK：" + result.getAllErrors());
            List<String> schemes = new ArrayList<>();
            if (result.isVerifiedUsingV1Scheme()) schemes.add("V1");
            if (result.isVerifiedUsingV2Scheme()) schemes.add("V2");
            if (result.isVerifiedUsingV3Scheme()) schemes.add("V3");
            Files.move(staged, dst, StandardCopyOption.REPLACE_EXISTING);
            return identity + "  已验签 " + String.join("/", schemes);
        } finally {
            Files.deleteIfExists(staged);
        }
    }

    static void signInPlace(Path apk, Config cfg) throws Exception {
        Path tmp = apk.resolveSibling(apk.getFileName().toString() + ".signed.tmp");
        try {
            signApk(apk, tmp, cfg);
            Files.move(tmp, apk, StandardCopyOption.REPLACE_EXISTING);
        } finally {
            Files.deleteIfExists(tmp);
        }
    }

    private static String doSign(Path src, Path dst, Config cfg) throws Exception {
        Identity id = load(cfg);
        ApkSigner.SignerConfig signerConfig = new ApkSigner.SignerConfig.Builder(
                "CERT", id.key, id.certs).build();
        if (Files.exists(dst)) Files.delete(dst);
        new ApkSigner.Builder(List.of(signerConfig))
                .setInputApk(src.toFile())
                .setOutputApk(dst.toFile())
                .setV1SigningEnabled(cfg.v1)
                .setV2SigningEnabled(cfg.v2)
                .setV3SigningEnabled(cfg.v3)
                .setV4SigningEnabled(false)
                .build()
                .sign();
        System.err.println("signed " + dst.getFileName() + "  " + id.subject);
        return id.subject;
    }

    private static Identity load(Config cfg) throws Exception {
        char[] storePass = cfg.storePass.toCharArray();
        char[] keyPass = cfg.keyPass.toCharArray();
        KeyStore ks = loadStore(cfg.keystore, storePass);
        String alias = cfg.alias;
        if (alias == null || alias.isBlank()) {
            Enumeration<String> aliases = ks.aliases();
            if (!aliases.hasMoreElements()) throw new IllegalArgumentException("keystore 里没有别名");
            alias = aliases.nextElement();
        }
        if (!ks.containsAlias(alias)) throw new IllegalArgumentException("keystore 里没有别名 " + alias);
        PrivateKey key = (PrivateKey) ks.getKey(alias, keyPass);
        if (key == null) throw new IllegalArgumentException("别名 " + alias + " 不是私钥（密码是否正确？）");
        var chain = ks.getCertificateChain(alias);
        if (chain == null || chain.length == 0) throw new IllegalArgumentException("别名 " + alias + " 没有证书链");
        List<X509Certificate> certs = new ArrayList<>();
        for (var c : chain) certs.add((X509Certificate) c);
        String subject = certs.get(0).getSubjectX500Principal().getName();
        return new Identity(key, certs, subject + " (alias=" + alias + ")");
    }

    private static KeyStore loadStore(Path file, char[] password) throws Exception {
        Exception last = null;
        for (String type : List.of("PKCS12", "JKS", "BKS")) {
            try (InputStream in = Files.newInputStream(file)) {
                KeyStore ks = KeyStore.getInstance(type);
                ks.load(in, password);
                return ks;
            } catch (Exception e) {
                last = e;
            }
        }
        throw new IllegalArgumentException("无法读取 keystore：" + (last == null ? "" : last.getMessage()));
    }

    private record Identity(PrivateKey key, List<X509Certificate> certs, String subject) {}

    private static String str(JsonObject o, String key) {
        if (o == null || !o.has(key) || o.get(key).isJsonNull()) return "";
        return o.get(key).getAsString();
    }

    private SignService() {}
}
