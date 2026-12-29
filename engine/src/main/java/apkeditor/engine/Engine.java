package apkeditor.engine;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import java.nio.file.Path;

final class Engine {
    private final ApkWorkspace workspace = new ApkWorkspace();

    JsonObject dispatch(String cmd, JsonObject req) throws Exception {
        return switch (cmd == null ? "" : cmd) {
            case "ping" -> ping();
            case "open" -> {
                workspace.open(path(req, "apk"));
                yield workspace.inspect();
            }
            case "inspect" -> workspace.inspect();
            case "search" -> workspace.search(str(req, "dex"), str(req, "query"), str(req, "scope"),
                    req.has("limit") ? req.get("limit").getAsInt() : 300);
            case "classes" -> workspace.classes(str(req, "dex"), str(req, "query"));
            case "methods" -> workspace.methods(str(req, "dex"), str(req, "type"));
            case "smali" -> workspace.smali(str(req, "dex"), str(req, "type"));
            case "save-smali", "save_smali" -> workspace.saveSmali(str(req, "dex"), str(req, "smali"));
            case "apply-rules", "apply_rules" -> {
                JsonArray rules = req.has("rules") && req.get("rules").isJsonArray()
                        ? req.getAsJsonArray("rules") : new JsonArray();
                yield workspace.applyRules(rules);
            }
            case "export" -> workspace.export(path(req, "out"),
                    !req.has("zipalign") || req.get("zipalign").getAsBoolean(),
                    SignService.parse(req));
            case "check-signing" -> {
                SignService.Config config = SignService.parse(req);
                JsonObject o = new JsonObject();
                o.addProperty("signer", SignService.validate(config));
                yield o;
            }
            case "manifest" -> workspace.manifest(req.has("reload") && req.get("reload").getAsBoolean());
            case "save-manifest", "save_manifest" -> workspace.saveManifest(str(req, "xml"));
            case "inspect-bundle", "inspect_bundle" -> FormatService.inspect(path(req, "path"));
            case "convert" -> FormatService.convert(req);
            case "close" -> {
                workspace.close();
                JsonObject o = new JsonObject();
                o.addProperty("closed", true);
                yield o;
            }
            default -> throw new IllegalArgumentException("未知命令 " + cmd);
        };
    }

    private static JsonObject ping() {
        JsonObject o = new JsonObject();
        o.addProperty("name", "apkEditor-engine");
        o.addProperty("version", "1.0.0");
        o.addProperty("smali", "baksmali/smali 3.0.9");
        return o;
    }

    private static String str(JsonObject o, String key) {
        if (o == null || !o.has(key) || o.get(key).isJsonNull()) return "";
        return o.get(key).getAsString();
    }

    private static Path path(JsonObject o, String key) {
        String s = str(o, key);
        if (s.isBlank()) throw new IllegalArgumentException("缺少 " + key);
        return Path.of(s);
    }
}
