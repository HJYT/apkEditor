package apkeditor.engine;

import org.w3c.dom.Attr;
import org.w3c.dom.Document;
import org.w3c.dom.Element;
import org.w3c.dom.NamedNodeMap;
import org.w3c.dom.Node;

import javax.xml.parsers.DocumentBuilderFactory;
import java.io.ByteArrayInputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import javax.xml.XMLConstants;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

/** Binary Android XML (AXML) decoder/encoder for AndroidManifest.xml. */
final class Axml {
    static final String ANDROID_NS = "http://schemas.android.com/apk/res/android";
    static final String XMLNS_NS = "http://www.w3.org/2000/xmlns/";

    private static final int RES_XML = 0x0003;
    private static final int RES_STRING_POOL = 0x0001;
    private static final int RES_XML_RESOURCE_MAP = 0x0180;
    private static final int XML_START_NS = 0x0100;
    private static final int XML_END_NS = 0x0101;
    private static final int XML_START_ELEMENT = 0x0102;
    private static final int XML_END_ELEMENT = 0x0103;
    private static final int XML_CDATA = 0x0104;

    private static final int TYPE_NULL = 0;
    private static final int TYPE_REFERENCE = 1;
    private static final int TYPE_ATTRIBUTE = 2;
    private static final int TYPE_STRING = 3;
    private static final int TYPE_INT_DEC = 16;
    private static final int TYPE_INT_HEX = 17;
    private static final int TYPE_INT_BOOLEAN = 18;

    private static final Map<String, Integer> ATTR_IDS = new LinkedHashMap<>();

    static {
        put("theme", 0x01010000);
        put("label", 0x01010001);
        put("icon", 0x01010002);
        put("name", 0x01010003);
        put("manageSpaceActivity", 0x01010004);
        put("allowClearUserData", 0x01010005);
        put("permission", 0x01010006);
        put("readPermission", 0x01010007);
        put("writePermission", 0x01010008);
        put("protectionLevel", 0x01010009);
        put("permissionGroup", 0x0101000a);
        put("sharedUserId", 0x0101000b);
        put("hasCode", 0x0101000c);
        put("persistent", 0x0101000d);
        put("enabled", 0x0101000e);
        put("debuggable", 0x0101000f);
        put("exported", 0x01010010);
        put("process", 0x01010011);
        put("taskAffinity", 0x01010012);
        put("multiprocess", 0x01010013);
        put("finishOnTaskLaunch", 0x01010014);
        put("clearTaskOnLaunch", 0x01010015);
        put("stateNotNeeded", 0x01010016);
        put("excludeFromRecents", 0x01010017);
        put("authorities", 0x01010018);
        put("syncable", 0x01010019);
        put("initOrder", 0x0101001a);
        put("grantUriPermissions", 0x0101001b);
        put("priority", 0x0101001c);
        put("launchMode", 0x0101001d);
        put("screenOrientation", 0x0101001e);
        put("configChanges", 0x0101001f);
        put("description", 0x01010020);
        put("targetPackage", 0x01010021);
        put("handleProfiling", 0x01010022);
        put("functionalTest", 0x01010023);
        put("value", 0x01010024);
        put("resource", 0x01010025);
        put("hasCode", 0x0101000c);
        put("targetActivity", 0x01010202);
        put("minSdkVersion", 0x0101020c);
        put("versionCode", 0x0101021b);
        put("versionName", 0x0101021c);
        put("reqTouchScreen", 0x01010227);
        put("reqKeyboardType", 0x01010228);
        put("reqHardKeyboard", 0x01010229);
        put("reqNavigation", 0x0101022a);
        put("windowSoftInputMode", 0x0101022b);
        put("noHistory", 0x0101022d);
        put("fileProcess", 0x01010244);
        put("backupAgent", 0x0101027f);
        put("allowBackup", 0x01010280);
        put("glEsVersion", 0x01010281);
        put("neverForLocation", 0x01010547);
        put("required", 0x0101028e);
        put("targetSdkVersion", 0x01010270);
        put("maxSdkVersion", 0x01010271);
        put("testOnly", 0x01010272);
        put("anyDensity", 0x0101026c);
        put("vmSafeMode", 0x010102b8);
        put("installLocation", 0x010102b7);
        put("logo", 0x010102be);
        put("hardwareAccelerated", 0x010102d3);
        put("largeHeap", 0x0101035a);
        put("supportsRtl", 0x010103af);
        put("isolatedProcess", 0x010103a9);
        put("fontFamily", 0x010103ac);
        put("resizeableActivity", 0x010104f6);
        put("networkSecurityConfig", 0x01010527);
        put("roundIcon", 0x0101052c);
        put("extractNativeLibs", 0x010104ea);
        put("usesCleartextTraffic", 0x010104ec);
        put("appComponentFactory", 0x0101055c);
        put("requestLegacyExternalStorage", 0x0101054e);
        put("compileSdkVersion", 0x01010572);
        put("compileSdkVersionCodename", 0x01010573);
        put("directBootAware", 0x01010505);
        put("visibleToInstantApps", 0x01010532);
        put("splitName", 0x01010546);
        put("banner", 0x010103f2);
        put("fullBackupOnly", 0x01010473);
        put("fullBackupContent", 0x010104d5);
        put("dataExtractionRules", 0x0101063e);
        put("enableOnBackInvokedCallback", 0x010106be);
        put("localeConfig", 0x010106b8);
        put("gwpAsanMode", 0x0101064d);
        put("allowAudioPlaybackCapture", 0x010105de);
        put("hasFragileUserData", 0x010105d4);
        put("cantSaveState", 0x010105d6);
        put("crossProfile", 0x010105bd);
        put("forceQueryable", 0x01010557);
        put("knownActivityEmbeddingCerts", 0x01010669);
        put("enableOnBackInvokedCallback", 0x010106be);
        put("requiredFeature", 0x01010554);
        put("requiredNotFeature", 0x01010555);
        put("isGame", 0x010103f4);
        put("usesNonSdkApi", 0x01010533);
        put("appCategory", 0x01010545);
        put("foregroundServiceType", 0x010105d7);
        put("singleUser", 0x010103bf);
        put("forceQueryable", 0x010105e7);
        put("attributionsAreUserVisible", 0x01010668);
        put("sharedUserLabel", 0x0101061b);
        put("zygotePreloadName", 0x0101055a);
        put("useEmbeddedDex", 0x0101054f);
        put("allowNativeHeapPointerTagging", 0x01010606);
        put("memtagMode", 0x0101064d);
        put("nativeHeapZeroInitialized", 0x0101064e);
        put("requestRawExternalStorageAccess", 0x0101064f);
        put("canDisplayOnRemoteDevices", 0x010106c4);
        put("pageSizeCompat", 0x0101071a);
    }

    private static void put(String name, int id) {
        ATTR_IDS.put(name, id);
    }

    static final class Decoded {
        final String xml;
        final Map<String, Integer> attrIds;

        Decoded(String xml, Map<String, Integer> attrIds) {
            this.xml = xml;
            this.attrIds = attrIds;
        }
    }

    static Decoded decode(byte[] data) {
        if (data == null || data.length < 8) throw new IllegalArgumentException("清单为空");
        ByteBuffer b = ByteBuffer.wrap(data).order(ByteOrder.LITTLE_ENDIAN);
        int type = u16(b);
        int headerSize = u16(b);
        int fileSize = b.getInt();
        if (type != RES_XML) throw new IllegalArgumentException("不是二进制 AndroidManifest（type=0x"
                + Integer.toHexString(type) + "）");
        if (headerSize < 8 || fileSize > data.length) throw new IllegalArgumentException("清单头损坏");
        b.position(headerSize);

        String[] pool = null;
        int[] resMap = new int[0];
        List<XNode> stack = new ArrayList<>();
        XNode root = null;
        List<Ns> pendingNs = new ArrayList<>();
        Map<String, String> prefixByUri = new LinkedHashMap<>();

        while (b.position() + 8 <= fileSize && b.position() + 8 <= data.length) {
            int pos = b.position();
            int ctype = u16(b);
            int chSize = u16(b);
            int csize = b.getInt();
            if (csize < 8 || pos + csize > data.length) break;
            int limit = pos + csize;
            switch (ctype) {
                case RES_STRING_POOL -> pool = readPool(b, pos, chSize, csize);
                case RES_XML_RESOURCE_MAP -> {
                    int n = (csize - 8) / 4;
                    resMap = new int[Math.max(n, 0)];
                    b.position(pos + 8);
                    for (int i = 0; i < n; i++) resMap[i] = b.getInt();
                }
                case XML_START_NS -> {
                    skipNode(b, chSize);
                    int prefix = b.getInt();
                    int uri = b.getInt();
                    String p = str(pool, prefix);
                    String u = str(pool, uri);
                    pendingNs.add(new Ns(p, u));
                    prefixByUri.putIfAbsent(u, p);
                }
                case XML_END_NS -> skipNode(b, chSize);
                case XML_START_ELEMENT -> {
                    skipNode(b, chSize);
                    int nsIdx = b.getInt();
                    int nameIdx = b.getInt();
                    int attrStart = u16(b);
                    int attrSize = u16(b);
                    int attrCount = u16(b);
                    u16(b);
                    u16(b);
                    u16(b);
                    XNode el = new XNode();
                    el.ns = str(pool, nsIdx);
                    el.name = str(pool, nameIdx);
                    el.nsDecls.addAll(pendingNs);
                    pendingNs.clear();
                    if (stack.isEmpty()) root = el;
                    else stack.get(stack.size() - 1).children.add(el);
                    int attrPos = pos + chSize + attrStart;
                    for (int i = 0; i < attrCount; i++) {
                        b.position(attrPos + i * Math.max(attrSize, 20));
                        int ans = b.getInt();
                        int aname = b.getInt();
                        int raw = b.getInt();
                        u16(b);
                        b.get();
                        int dtype = b.get() & 0xff;
                        int ddata = b.getInt();
                        XAttr a = new XAttr();
                        a.ns = str(pool, ans);
                        a.name = str(pool, aname);
                        a.value = typed(pool, raw, dtype, ddata);
                        el.attrs.add(a);
                    }
                    stack.add(el);
                }
                case XML_END_ELEMENT -> {
                    skipNode(b, chSize);
                    if (!stack.isEmpty()) stack.remove(stack.size() - 1);
                }
                default -> {
                }
            }
            b.position(limit);
        }
        if (root == null) throw new IllegalArgumentException("清单里没有根元素");
        Map<String, Integer> ids = new LinkedHashMap<>();
        if (pool != null) {
            for (int i = 0; i < pool.length && i < resMap.length; i++) {
                if (pool[i] != null && !pool[i].isEmpty() && resMap[i] != 0) ids.put(pool[i], resMap[i]);
            }
        }
        StringBuilder sb = new StringBuilder(16 * 1024);
        sb.append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
        writeElem(sb, root, 0, prefixByUri);
        return new Decoded(sb.toString(), ids);
    }

    static byte[] encode(String xml, Map<String, Integer> extraIds) throws Exception {
        DocumentBuilderFactory f = DocumentBuilderFactory.newInstance();
        f.setNamespaceAware(true);
        f.setIgnoringComments(true);
        f.setExpandEntityReferences(false);
        try {
            f.setFeature(XMLConstants.FEATURE_SECURE_PROCESSING, true);
            f.setFeature("http://apache.org/xml/features/disallow-doctype-decl", true);
        } catch (Exception ignored) {
            // factory still usable
        }
        Document doc = f.newDocumentBuilder()
                .parse(new ByteArrayInputStream(xml.getBytes(StandardCharsets.UTF_8)));
        Element root = doc.getDocumentElement();
        if (root == null) throw new IllegalArgumentException("XML 没有根元素");

        Map<String, Integer> ids = new LinkedHashMap<>(ATTR_IDS);
        if (extraIds != null) ids.putAll(extraIds);

        Set<String> all = new LinkedHashSet<>();
        Set<String> attrNames = new LinkedHashSet<>();
        collect(root, all, attrNames);

        Pool pool = new Pool();
        List<Integer> resIds = new ArrayList<>();
        for (String name : attrNames) {
            Integer id = ids.get(name);
            if (id != null && id != 0) {
                pool.intern(name);
                resIds.add(id);
            }
        }
        for (String s : all) pool.intern(s);

        Buf buf = new Buf();
        int fileStart = buf.size();
        buf.u16(RES_XML);
        buf.u16(8);
        buf.u32(0);
        writePool(buf, pool);
        if (!resIds.isEmpty()) {
            int start = buf.size();
            buf.u16(RES_XML_RESOURCE_MAP);
            buf.u16(8);
            buf.u32(0);
            for (int id : resIds) buf.u32(id);
            buf.patch32(start + 4, buf.size() - start);
        }
        writeElement(buf, pool, root, 2);
        buf.patch32(fileStart + 4, buf.size() - fileStart);
        return buf.toBytes();
    }

    private static void collect(Element el, Set<String> all, Set<String> attrNames) {
        if (el.getNamespaceURI() != null) all.add(el.getNamespaceURI());
        all.add(el.getLocalName() != null ? el.getLocalName() : el.getTagName());
        NamedNodeMap map = el.getAttributes();
        for (int i = 0; i < map.getLength(); i++) {
            Attr a = (Attr) map.item(i);
            String ns = a.getNamespaceURI();
            String name = a.getLocalName() != null ? a.getLocalName() : a.getName();
            if (XMLNS_NS.equals(ns) || name.startsWith("xmlns")) {
                all.add(a.getValue());
                String prefix = name.equals("xmlns") ? "" : (name.contains(":") ? name.substring(name.indexOf(':') + 1) : name);
                if (a.getName().startsWith("xmlns:")) prefix = a.getName().substring(6);
                else if ("xmlns".equals(a.getName())) prefix = "";
                else if (XMLNS_NS.equals(ns)) prefix = name;
                all.add(prefix);
                all.add(a.getValue());
                continue;
            }
            if (ns != null) all.add(ns);
            all.add(name);
            all.add(a.getValue());
            attrNames.add(name);
        }
        for (Node c = el.getFirstChild(); c != null; c = c.getNextSibling()) {
            if (c instanceof Element child) collect(child, all, attrNames);
        }
    }

    private static void writeElement(Buf buf, Pool pool, Element el, int depth) {
        List<Ns> nsDecls = new ArrayList<>();
        NamedNodeMap map = el.getAttributes();
        for (int i = 0; i < map.getLength(); i++) {
            Attr a = (Attr) map.item(i);
            String q = a.getName();
            if (q.equals("xmlns") || q.startsWith("xmlns:") || XMLNS_NS.equals(a.getNamespaceURI())) {
                String prefix = q.equals("xmlns") ? "" : q.startsWith("xmlns:") ? q.substring(6)
                        : (a.getLocalName() != null ? a.getLocalName() : "");
                nsDecls.add(new Ns(prefix, a.getValue()));
            }
        }
        for (Ns ns : nsDecls) {
            int start = buf.size();
            buf.u16(XML_START_NS);
            buf.u16(16);
            buf.u32(0);
            buf.u32(depth);
            buf.u32(0xFFFFFFFF);
            buf.u32(pool.intern(ns.prefix));
            buf.u32(pool.intern(ns.uri));
            buf.patch32(start + 4, buf.size() - start);
        }

        List<Attr> attrs = new ArrayList<>();
        for (int i = 0; i < map.getLength(); i++) {
            Attr a = (Attr) map.item(i);
            String q = a.getName();
            if (q.equals("xmlns") || q.startsWith("xmlns:") || XMLNS_NS.equals(a.getNamespaceURI())) continue;
            attrs.add(a);
        }

        String local = el.getLocalName() != null ? el.getLocalName() : el.getTagName();
        int start = buf.size();
        buf.u16(XML_START_ELEMENT);
        buf.u16(16);
        buf.u32(0);
        buf.u32(depth);
        buf.u32(0xFFFFFFFF);
        buf.u32(nsIndex(pool, el.getNamespaceURI()));
        buf.u32(pool.intern(local));
        buf.u16(20);
        buf.u16(20);
        buf.u16(attrs.size());
        buf.u16(0);
        buf.u16(0);
        buf.u16(0);
        for (Attr a : attrs) {
            String name = a.getLocalName() != null ? a.getLocalName() : a.getName();
            String ns = a.getNamespaceURI();
            String value = a.getValue() != null ? a.getValue() : "";
            Typed t = infer(name, value);
            buf.u32(nsIndex(pool, ns));
            buf.u32(pool.intern(name));
            buf.u32(t.type == TYPE_STRING ? pool.intern(value) : 0xFFFFFFFF);
            buf.u16(8);
            buf.u8(0);
            buf.u8(t.type);
            buf.u32(t.type == TYPE_STRING ? pool.intern(value) : t.data);
        }
        buf.patch32(start + 4, buf.size() - start);

        for (Node c = el.getFirstChild(); c != null; c = c.getNextSibling()) {
            if (c instanceof Element child) writeElement(buf, pool, child, depth + 1);
        }

        int end = buf.size();
        buf.u16(XML_END_ELEMENT);
        buf.u16(16);
        buf.u32(0);
        buf.u32(depth);
        buf.u32(0xFFFFFFFF);
        buf.u32(nsIndex(pool, el.getNamespaceURI()));
        buf.u32(pool.intern(local));
        buf.patch32(end + 4, buf.size() - end);

        for (int i = nsDecls.size() - 1; i >= 0; i--) {
            Ns ns = nsDecls.get(i);
            int p = buf.size();
            buf.u16(XML_END_NS);
            buf.u16(16);
            buf.u32(0);
            buf.u32(depth);
            buf.u32(0xFFFFFFFF);
            buf.u32(pool.intern(ns.prefix));
            buf.u32(pool.intern(ns.uri));
            buf.patch32(p + 4, buf.size() - p);
        }
    }

    private static int nsIndex(Pool pool, String ns) {
        if (ns == null || ns.isEmpty() || XMLNS_NS.equals(ns)) return 0xFFFFFFFF;
        return pool.intern(ns);
    }

    private static Typed infer(String name, String value) {
        if ("true".equals(value) || "false".equals(value)) {
            return new Typed(TYPE_INT_BOOLEAN, "true".equals(value) ? 0xFFFFFFFF : 0);
        }
        if (value.startsWith("@0x") || value.startsWith("@0X")) {
            return new Typed(TYPE_REFERENCE, parseHex(value.substring(3)));
        }
        if (value.startsWith("?0x") || value.startsWith("?0X")) {
            return new Typed(TYPE_ATTRIBUTE, parseHex(value.substring(3)));
        }
        if (value.startsWith("0x") || value.startsWith("0X")) {
            return new Typed(TYPE_INT_HEX, parseHex(value.substring(2)));
        }
        if (isIntName(name) && isDec(value)) {
            return new Typed(TYPE_INT_DEC, Integer.parseUnsignedInt(value));
        }
        return new Typed(TYPE_STRING, 0);
    }

    private static boolean isIntName(String name) {
        return switch (name) {
            case "versionCode", "minSdkVersion", "targetSdkVersion", "maxSdkVersion",
                 "compileSdkVersion", "priority", "initOrder", "launchMode", "screenOrientation",
                 "configChanges", "windowSoftInputMode", "installLocation", "protectionLevel",
                 "glEsVersion", "foregroundServiceType", "memtagMode", "gwpAsanMode" -> true;
            default -> false;
        };
    }

    private static boolean isDec(String s) {
        if (s == null || s.isEmpty()) return false;
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (c < '0' || c > '9') return false;
        }
        return true;
    }

    private static int parseHex(String s) {
        String t = s.startsWith("0x") || s.startsWith("0X") ? s.substring(2) : s;
        return (int) Long.parseLong(t, 16);
    }

    private static void writePool(Buf buf, Pool pool) {
        int start = buf.size();
        buf.u16(RES_STRING_POOL);
        buf.u16(28);
        buf.u32(0);
        buf.u32(pool.strings.size());
        buf.u32(0);
        buf.u32(0);
        buf.u32(0);
        buf.u32(0);
        int offsetsAt = buf.size();
        for (int i = 0; i < pool.strings.size(); i++) buf.u32(0);
        int dataAt = buf.size();
        buf.patch32(start + 20, dataAt - start);
        for (int i = 0; i < pool.strings.size(); i++) {
            buf.patch32(offsetsAt + i * 4, buf.size() - dataAt);
            String s = pool.strings.get(i);
            buf.u16(s.length());
            for (int c = 0; c < s.length(); c++) buf.u16(s.charAt(c));
            buf.u16(0);
        }
        buf.pad4();
        buf.patch32(start + 4, buf.size() - start);
    }

    private static String[] readPool(ByteBuffer b, int pos, int headerSize, int chunkSize) {
        b.position(pos + 8);
        int stringCount = b.getInt();
        int styleCount = b.getInt();
        int flags = b.getInt();
        int stringsStart = b.getInt();
        b.getInt();
        boolean utf8 = (flags & (1 << 8)) != 0;
        int[] offsets = new int[stringCount];
        b.position(pos + headerSize);
        for (int i = 0; i < stringCount; i++) offsets[i] = b.getInt();
        String[] out = new String[stringCount];
        int data = pos + stringsStart;
        for (int i = 0; i < stringCount; i++) {
            int at = data + offsets[i];
            if (at < 0 || at >= b.capacity()) {
                out[i] = "";
                continue;
            }
            b.position(at);
            try {
                out[i] = utf8 ? readUtf8(b) : readUtf16(b);
            } catch (Exception e) {
                out[i] = "";
            }
        }
        return out;
    }

    private static String readUtf16(ByteBuffer b) {
        int len = b.getShort() & 0xffff;
        if ((len & 0x8000) != 0) len = ((len & 0x7fff) << 16) | (b.getShort() & 0xffff);
        StringBuilder sb = new StringBuilder(len);
        for (int i = 0; i < len; i++) sb.append((char) (b.getShort() & 0xffff));
        return sb.toString();
    }

    private static String readUtf8(ByteBuffer b) {
        int u16 = b.get() & 0xff;
        if ((u16 & 0x80) != 0) u16 = ((u16 & 0x7f) << 8) | (b.get() & 0xff);
        int u8 = b.get() & 0xff;
        if ((u8 & 0x80) != 0) u8 = ((u8 & 0x7f) << 8) | (b.get() & 0xff);
        byte[] raw = new byte[u8];
        b.get(raw);
        return new String(raw, StandardCharsets.UTF_8);
    }

    private static void skipNode(ByteBuffer b, int headerSize) {
        int nodeEnd = b.position() - 8 + headerSize;
        if (nodeEnd > b.position()) b.position(nodeEnd);
    }

    private static String str(String[] pool, int idx) {
        if (idx < 0 || pool == null || idx >= pool.length) return "";
        return pool[idx] == null ? "" : pool[idx];
    }

    private static String typed(String[] pool, int raw, int type, int data) {
        return switch (type) {
            case TYPE_STRING -> str(pool, raw >= 0 && pool != null && raw < pool.length ? raw : data);
            case TYPE_INT_BOOLEAN -> data != 0 ? "true" : "false";
            case TYPE_INT_DEC -> Integer.toUnsignedString(data);
            case TYPE_INT_HEX -> "0x" + Integer.toHexString(data);
            case TYPE_REFERENCE -> "@0x" + Integer.toHexString(data);
            case TYPE_ATTRIBUTE -> "?0x" + Integer.toHexString(data);
            case TYPE_NULL -> raw >= 0 ? str(pool, raw) : "";
            default -> raw >= 0 && raw != 0xFFFFFFFF ? str(pool, raw) : Integer.toUnsignedString(data);
        };
    }

    private static void writeElem(StringBuilder sb, XNode el, int indent, Map<String, String> prefixByUri) {
        indent(sb, indent);
        sb.append('<').append(qName(el.ns, el.name, prefixByUri));
        for (Ns ns : el.nsDecls) {
            sb.append(' ');
            if (ns.prefix == null || ns.prefix.isEmpty()) sb.append("xmlns=\"").append(esc(ns.uri)).append('"');
            else sb.append("xmlns:").append(ns.prefix).append("=\"").append(esc(ns.uri)).append('"');
        }
        for (XAttr a : el.attrs) {
            sb.append(' ').append(qName(a.ns, a.name, prefixByUri)).append("=\"").append(esc(a.value)).append('"');
        }
        if (el.children.isEmpty()) {
            sb.append("/>\n");
            return;
        }
        sb.append(">\n");
        for (XNode c : el.children) writeElem(sb, c, indent + 1, prefixByUri);
        indent(sb, indent);
        sb.append("</").append(qName(el.ns, el.name, prefixByUri)).append(">\n");
    }

    private static String qName(String ns, String name, Map<String, String> prefixByUri) {
        if (ns == null || ns.isEmpty()) return name;
        String p = prefixByUri.get(ns);
        if (p == null || p.isEmpty()) return name;
        return p + ":" + name;
    }

    private static void indent(StringBuilder sb, int n) {
        sb.append("  ".repeat(Math.max(0, n)));
    }

    private static String esc(String s) {
        if (s == null) return "";
        return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace("\"", "&quot;");
    }

    private static int u16(ByteBuffer b) {
        return b.getShort() & 0xffff;
    }

    private static final class XNode {
        String ns = "";
        String name = "";
        List<Ns> nsDecls = new ArrayList<>();
        List<XAttr> attrs = new ArrayList<>();
        List<XNode> children = new ArrayList<>();
    }

    private static final class XAttr {
        String ns = "";
        String name = "";
        String value = "";
    }

    private static final class Ns {
        final String prefix;
        final String uri;

        Ns(String prefix, String uri) {
            this.prefix = prefix == null ? "" : prefix;
            this.uri = uri == null ? "" : uri;
        }
    }

    private static final class Pool {
        final List<String> strings = new ArrayList<>();
        final Map<String, Integer> index = new LinkedHashMap<>();

        int intern(String s) {
            if (s == null) s = "";
            Integer i = index.get(s);
            if (i != null) return i;
            int n = strings.size();
            strings.add(s);
            index.put(s, n);
            return n;
        }
    }

    private static final class Typed {
        final int type;
        final int data;

        Typed(int type, int data) {
            this.type = type;
            this.data = data;
        }
    }

    private static final class Buf {
        private byte[] a = new byte[1 << 16];
        private int p;

        int size() {
            return p;
        }

        void u8(int v) {
            grow(1);
            a[p++] = (byte) v;
        }

        void u16(int v) {
            grow(2);
            a[p++] = (byte) v;
            a[p++] = (byte) (v >>> 8);
        }

        void u32(int v) {
            grow(4);
            a[p++] = (byte) v;
            a[p++] = (byte) (v >>> 8);
            a[p++] = (byte) (v >>> 16);
            a[p++] = (byte) (v >>> 24);
        }

        void pad4() {
            while ((p & 3) != 0) u8(0);
        }

        void patch32(int at, int v) {
            a[at] = (byte) v;
            a[at + 1] = (byte) (v >>> 8);
            a[at + 2] = (byte) (v >>> 16);
            a[at + 3] = (byte) (v >>> 24);
        }

        byte[] toBytes() {
            byte[] o = new byte[p];
            System.arraycopy(a, 0, o, 0, p);
            return o;
        }

        private void grow(int n) {
            if (p + n <= a.length) return;
            int cap = a.length;
            while (p + n > cap) cap *= 2;
            byte[] na = new byte[cap];
            System.arraycopy(a, 0, na, 0, p);
            a = na;
        }
    }

    private Axml() {}
}
