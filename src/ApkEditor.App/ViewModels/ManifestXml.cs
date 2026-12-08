using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ApkEditor.App.ViewModels;

internal static class ManifestXml
{
    public static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";

    public static XDocument Parse(string xml) => XDocument.Parse(xml);

    public static string Serialize(XDocument doc)
    {
        var settings = new XmlWriterSettings
        {
            Indent = true,
            IndentChars = "  ",
            OmitXmlDeclaration = true,
            NewLineChars = "\n",
            NewLineHandling = NewLineHandling.Replace
        };
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
        using (var writer = XmlWriter.Create(sb, settings))
            doc.Save(writer);
        return sb.ToString().Replace("\r\n", "\n");
    }

    public static string AndroidAttr(XElement? el, string name) =>
        el?.Attribute(Android + name)?.Value
        ?? el?.Attribute(name)?.Value
        ?? "";

    public static string PlainAttr(XElement? el, string name) =>
        el?.Attribute(name)?.Value ?? "";

    public static void SetAndroid(XElement el, string name, string? value)
    {
        var xname = Android + name;
        if (string.IsNullOrWhiteSpace(value)) el.Attribute(xname)?.Remove();
        else el.SetAttributeValue(xname, value);
    }

    public static void SetPlain(XElement el, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) el.Attribute(name)?.Remove();
        else el.SetAttributeValue(name, value);
    }

    public static bool IsTrue(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    public static XElement? Application(XDocument doc) =>
        doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "application");

    public static XElement EnsureApplication(XDocument doc)
    {
        var app = Application(doc);
        if (app is not null) return app;
        app = new XElement("application");
        doc.Root?.Add(app);
        return app;
    }

    public static XElement EnsureUsesSdk(XDocument doc)
    {
        var sdk = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "uses-sdk");
        if (sdk is not null) return sdk;
        sdk = new XElement("uses-sdk");
        var app = Application(doc);
        if (app is not null) app.AddBeforeSelf(sdk);
        else doc.Root?.AddFirst(sdk);
        return sdk;
    }

    public static IEnumerable<XElement> Permissions(XDocument doc) =>
        doc.Root?.Elements().Where(e =>
            e.Name.LocalName is "uses-permission" or "uses-permission-sdk-23") ?? [];

    public static IEnumerable<XElement> Features(XDocument doc) =>
        doc.Root?.Elements().Where(e => e.Name.LocalName == "uses-feature") ?? [];

    public static void AddPermission(XDocument doc, string name, bool sdk23)
    {
        var el = new XElement(sdk23 ? "uses-permission-sdk-23" : "uses-permission",
            new XAttribute(Android + "name", name));
        var app = Application(doc);
        if (app is not null) app.AddBeforeSelf(el);
        else doc.Root?.Add(el);
    }

    public static void AddFeature(XDocument doc, string name)
    {
        var el = new XElement("uses-feature",
            new XAttribute(Android + "name", name),
            new XAttribute(Android + "required", "true"));
        var app = Application(doc);
        if (app is not null) app.AddBeforeSelf(el);
        else doc.Root?.Add(el);
    }

    public static IEnumerable<XElement> Components(XDocument doc)
    {
        var app = Application(doc);
        if (app is null) yield break;
        foreach (var el in app.Elements())
        {
            if (el.Name.LocalName is "activity" or "activity-alias" or "service" or "receiver" or "provider")
                yield return el;
        }
    }

    public static bool IsLauncher(XElement component)
    {
        foreach (var filter in component.Elements().Where(e => e.Name.LocalName == "intent-filter"))
        {
            var main = filter.Elements().Any(e =>
                e.Name.LocalName == "action" &&
                AndroidAttr(e, "name") == "android.intent.action.MAIN");
            var launcher = filter.Elements().Any(e =>
                e.Name.LocalName == "category" &&
                AndroidAttr(e, "name") == "android.intent.category.LAUNCHER");
            if (main && launcher) return true;
        }
        return false;
    }

    public static string KindLabel(string local) => local switch
    {
        "activity" => "Activity",
        "activity-alias" => "Alias",
        "service" => "Service",
        "receiver" => "Receiver",
        "provider" => "Provider",
        _ => local
    };
}
