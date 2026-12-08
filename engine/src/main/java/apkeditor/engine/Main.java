package apkeditor.engine;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;

/** NDJSON stdin/stdout worker. One JSON object per line, logs go to stderr. */
public final class Main {
    public static void main(String[] args) {
        Gson gson = new GsonBuilder().disableHtmlEscaping().create();
        Engine engine = new Engine();
        BufferedReader in = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.UTF_8), 1 << 16);
        PrintWriter out = new PrintWriter(new OutputStreamWriter(System.out, StandardCharsets.UTF_8), true);
        try {
            String line;
            while ((line = in.readLine()) != null) {
                if (line.isBlank()) continue;
                JsonObject req;
                long id = -1;
                try {
                    req = JsonParser.parseString(line).getAsJsonObject();
                    if (req.has("id")) id = req.get("id").getAsLong();
                    String cmd = req.has("cmd") ? req.get("cmd").getAsString() : "";
                    JsonObject data = engine.dispatch(cmd, req);
                    JsonObject res = new JsonObject();
                    res.addProperty("id", id);
                    res.addProperty("ok", true);
                    res.add("data", data);
                    out.println(gson.toJson(res));
                } catch (Exception e) {
                    JsonObject res = new JsonObject();
                    res.addProperty("id", id);
                    res.addProperty("ok", false);
                    res.addProperty("error", message(e));
                    out.println(gson.toJson(res));
                    e.printStackTrace(System.err);
                }
                out.flush();
            }
        } catch (Exception e) {
            e.printStackTrace(System.err);
            System.exit(2);
        }
    }

    private static String message(Throwable e) {
        String m = e.getMessage();
        if (m == null || m.isBlank()) m = e.getClass().getSimpleName();
        Throwable c = e.getCause();
        if (c != null && c.getMessage() != null && !c.getMessage().isBlank()) {
            m = m + " (" + c.getMessage() + ")";
        }
        return m;
    }
}
