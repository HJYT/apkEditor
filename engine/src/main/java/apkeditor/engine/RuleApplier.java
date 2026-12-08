package apkeditor.engine;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.io.IOException;
import java.util.ArrayList;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

final class RuleApplier {
    private static final Pattern METHOD_HEADER = Pattern.compile("(?m)^\\.method\\b[^\\r\\n]*");

    record Result(String ruleId, String name, boolean ok, String message, String dex, String type) {}

    static List<Result> apply(ApkWorkspace workspace, JsonArray rules) throws Exception {
        List<Result> results = new ArrayList<>();
        if (rules == null) return results;
        for (JsonElement el : rules) {
            if (!el.isJsonObject()) continue;
            JsonObject rule = el.getAsJsonObject();
            String id = str(rule, "id", "");
            String name = str(rule, "name", id);
            boolean enabled = !rule.has("enabled") || rule.get("enabled").getAsBoolean();
            if (!enabled) {
                results.add(new Result(id, name, true, "跳过（未启用）", null, null));
                continue;
            }
            try {
                results.add(applyOne(workspace, rule, id, name));
            } catch (Exception e) {
                results.add(new Result(id, name, false, e.getMessage(), null, null));
            }
        }
        return results;
    }

    private static Result applyOne(ApkWorkspace workspace, JsonObject rule, String id, String name) throws Exception {
        JsonObject match = rule.has("match") ? rule.getAsJsonObject("match") : new JsonObject();
        JsonObject action = rule.has("action") ? rule.getAsJsonObject("action") : new JsonObject();
        String classPat = str(match, "class", "");
        String method = str(match, "method", "");
        String proto = str(match, "proto", "");
        String dexHint = str(match, "dex", "");
        if (classPat.isBlank() || method.isEmpty()) {
            throw new IOException("规则缺少 class 或 method");
        }
        ApkWorkspace.ClassHit hit = workspace.findClassGlob(classPat, dexHint);
        String type = hit.type();
        String dex = hit.dex();
        DexService svc = workspace.dex(dex);
        String smali = svc.disassemble(type);
        String actionType = str(action, "type", "replace-method-body").toLowerCase();
        String patched = switch (actionType) {
            case "return-true", "return_true" -> replaceMethod(smali, method, proto, bodyFor(smali, method, proto, "true"));
            case "return-false", "return_false" -> replaceMethod(smali, method, proto, bodyFor(smali, method, proto, "false"));
            case "return-void", "return_void", "nop-method", "nop_method" ->
                    replaceMethod(smali, method, proto, bodyFor(smali, method, proto, "void"));
            case "replace-method-body", "replace_method_body", "replace-body" ->
                    replaceMethod(smali, method, proto, customBody(action, smali, method, proto));
            case "insert-prologue", "insert_prologue" -> insertPrologue(smali, method, proto, str(action, "smali", ""));
            default -> throw new IOException("未知动作 " + actionType);
        };
        workspace.saveSmali(dex, patched);
        return new Result(id, name, true, "已修改 " + DexService.pretty(type) + "." + method, dex, type);
    }

    static String replaceMethod(String smali, String method, String proto, String newInner) throws IOException {
        Matcher m = METHOD_HEADER.matcher(smali);
        while (m.find()) {
            String header = m.group();
            if (!headerMatches(header, method, proto)) continue;
            int bodyStart = m.end();
            int end = indexOfEndMethod(smali, bodyStart);
            if (end < 0) throw new IOException("方法 " + method + " 没有 .end method");
            String inner = newInner.endsWith("\n") ? newInner : newInner + "\n";
            if (!inner.startsWith("\n")) inner = "\n" + inner;
            return smali.substring(0, bodyStart) + inner + smali.substring(end);
        }
        throw new IOException("没有匹配到方法 " + method + proto);
    }

    static String insertPrologue(String smali, String method, String proto, String snippet) throws IOException {
        if (snippet == null || snippet.isBlank()) throw new IOException("insert-prologue 需要 action.smali");
        Matcher m = METHOD_HEADER.matcher(smali);
        while (m.find()) {
            String header = m.group();
            if (!headerMatches(header, method, proto)) continue;
            int bodyStart = m.end();
            int end = indexOfEndMethod(smali, bodyStart);
            if (end < 0) throw new IOException("方法 " + method + " 没有 .end method");
            String body = smali.substring(bodyStart, end);
            int insertAt = bodyStart;
            int regs = indexOfDirective(body, ".registers");
            if (regs < 0) regs = indexOfDirective(body, ".locals");
            if (regs >= 0) {
                int lineEnd = body.indexOf('\n', regs);
                insertAt = bodyStart + (lineEnd < 0 ? regs : lineEnd + 1);
            }
            String inject = snippet.endsWith("\n") ? snippet : snippet + "\n";
            if (!inject.startsWith("\n") && insertAt > 0 && smali.charAt(insertAt - 1) != '\n') inject = "\n" + inject;
            return smali.substring(0, insertAt) + inject + smali.substring(insertAt);
        }
        throw new IOException("没有匹配到方法 " + method + proto);
    }

    private static String customBody(JsonObject action, String smali, String method, String proto) {
        String text = str(action, "smali", "");
        if (action.has("lines") && action.get("lines").isJsonArray()) {
            StringBuilder sb = new StringBuilder();
            for (JsonElement line : action.getAsJsonArray("lines")) {
                sb.append("    ").append(line.getAsString()).append('\n');
            }
            text = sb.toString();
        }
        if (text.isBlank()) throw new IllegalArgumentException("replace-method-body 需要 action.smali");
        String header = findHeader(smali, method, proto);
        boolean isStatic = header != null && header.contains(" static ");
        if (!text.contains(".registers") && !text.contains(".locals")) {
            int regs = action.has("registers") ? action.get("registers").getAsInt() : (isStatic ? 2 : 3);
            text = "    .registers " + regs + "\n" + text;
        }
        return text;
    }

    private static String bodyFor(String smali, String method, String proto, String kind) {
        String header = findHeader(smali, method, proto);
        boolean isStatic = header != null && header.contains(" static ");
        String tail = header == null ? method + proto : header.substring(header.lastIndexOf(' ') + 1);
        String p = proto == null || proto.isBlank() ? protoOf(tail) : proto;
        char ret = returnChar(p);
        return switch (kind) {
            case "true" -> {
                if (ret != 'Z') throw new IllegalArgumentException("return-true 只适用于返回 boolean 的方法，当前 " + p);
                yield registers(isStatic, 1) + "    const/4 v0, 0x1\n    return v0\n";
            }
            case "false" -> {
                if (ret == 'V') throw new IllegalArgumentException("void 方法请用 return-void");
                if (ret == 'L' || ret == '[') yield registers(isStatic, 1) + "    const/4 v0, 0x0\n    return-object v0\n";
                if (ret == 'J' || ret == 'D') yield registers(isStatic, 2) + "    const-wide/16 v0, 0x0\n    return-wide v0\n";
                yield registers(isStatic, 1) + "    const/4 v0, 0x0\n    return v0\n";
            }
            default -> {
                if (ret != 'V' && (kind.equals("void"))) {
                    // nop-method on non-void still returns zero
                    if (ret == 'L' || ret == '[') yield registers(isStatic, 1) + "    const/4 v0, 0x0\n    return-object v0\n";
                    if (ret == 'J' || ret == 'D') yield registers(isStatic, 2) + "    const-wide/16 v0, 0x0\n    return-wide v0\n";
                    if (ret != 'V') yield registers(isStatic, 1) + "    const/4 v0, 0x0\n    return v0\n";
                }
                yield registers(isStatic, 0) + "    return-void\n";
            }
        };
    }

    private static String registers(boolean isStatic, int extra) {
        int params = isStatic ? 0 : 1;
        int n = Math.max(1, params + extra);
        return "    .registers " + n + "\n";
    }

    private static boolean headerMatches(String header, String method, String proto) {
        String tail = header.substring(header.lastIndexOf(' ') + 1);
        if (proto == null || proto.isBlank()) {
            return tail.startsWith(method + "(");
        }
        return tail.equals(method + proto);
    }

    private static String findHeader(String smali, String method, String proto) {
        Matcher m = METHOD_HEADER.matcher(smali);
        while (m.find()) {
            if (headerMatches(m.group(), method, proto)) return m.group();
        }
        return null;
    }

    private static int indexOfEndMethod(String smali, int from) {
        int a = smali.indexOf("\n.end method", from);
        int b = smali.indexOf("\r\n.end method", from);
        if (a < 0) return b;
        if (b < 0) return a;
        return Math.min(a, b);
    }

    private static int indexOfDirective(String body, String directive) {
        int i = body.indexOf("\n    " + directive);
        if (i >= 0) return i + 1;
        i = body.indexOf("\n" + directive);
        if (i >= 0) return i + 1;
        if (body.trim().startsWith(directive)) return 0;
        return -1;
    }

    private static String protoOf(String tail) {
        int p = tail.indexOf('(');
        return p >= 0 ? tail.substring(p) : "";
    }

    private static char returnChar(String proto) {
        if (proto == null || proto.isEmpty()) return 'V';
        int close = proto.indexOf(')');
        if (close < 0 || close + 1 >= proto.length()) return 'V';
        return proto.charAt(close + 1);
    }

    private static String str(JsonObject o, String key, String fallback) {
        if (o == null || !o.has(key) || o.get(key).isJsonNull()) return fallback;
        JsonElement e = o.get(key);
        if (e.isJsonArray()) {
            StringBuilder sb = new StringBuilder();
            for (JsonElement line : e.getAsJsonArray()) {
                if (sb.length() > 0) sb.append('\n');
                sb.append(line.getAsString());
            }
            return sb.toString();
        }
        return e.getAsString();
    }
}
