using System.Text;
using System.Text.Json;

namespace CommonLibraries.AspNetCore.Services.AppSettingsPatch;

/// <summary>
/// A JSON file that keeps its comments, which <see cref="JsonDocument"/> drops. Accepts what ASP.NET Core accepts in
/// <c>appsettings.json</c>: comments and trailing commas. Values keep their text exactly, so a number or date is never rounded.
/// </summary>
internal sealed class JsonDocumentWithComments
{
    private const string Indent = "  ";

    private readonly Container _root;
    private readonly string[] _header;

    private JsonDocumentWithComments(Container root, string[] header)
    {
        _root = root;
        _header = header;
    }

    public static JsonDocumentWithComments Parse(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes,
            new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Allow });
        var header = new List<string>();
        while (reader.Read() && reader.TokenType == JsonTokenType.Comment)
            header.Add(reader.GetComment());
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("The file must hold a JSON object.");
        var root = readContainer(ref reader, bytes);
        // Finds what is wrong after the closing brace.
        while (reader.Read())
        {
        }
        return new JsonDocumentWithComments(root, [.. header]);
    }

    /// <summary>
    /// This document with the values of <paramref name="other"/>. Lists are taken over whole. A value of another kind, such as
    /// a text where this document has an object, is not: the setting has changed its meaning.
    /// </summary>
    /// <param name="other">Holds the values.</param>
    /// <param name="keepUnknown">True to keep what only the other document has.</param>
    public JsonDocumentWithComments WithValuesOf(JsonDocumentWithComments other, bool keepUnknown) =>
        new(merge(_root, other._root, keepUnknown), _header);

    public string Write(string newLine)
    {
        var text = new StringBuilder();
        writeComments(text, _header, "", newLine);
        writeNode(text, _root, "", newLine);
        return text.ToString();
    }

    private static Container readContainer(ref Utf8JsonReader reader, byte[] json)
    {
        var isObject = reader.TokenType == JsonTokenType.StartObject;
        var members = new List<Member>();
        var comments = new List<string>();
        string? name = null;
        long lastEnd = 0;
        while (reader.Read())
            switch (reader.TokenType)
            {
                case JsonTokenType.Comment:
                    var comment = reader.GetComment();
                    // On the line of the last member, it is about that one and not about the next.
                    var sameLine = !json.AsSpan((int)lastEnd..(int)reader.TokenStartIndex).Contains((byte)'\n') && !comment.Contains('\n', StringComparison.Ordinal);
                    if (sameLine && name == null && members is [.., { LineComment: null } last])
                        members[^1] = last with { LineComment = comment };
                    else
                        comments.Add(comment);
                    break;
                case JsonTokenType.PropertyName:
                    name = reader.GetString();
                    break;
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    return new Container(isObject, [.. members], [.. comments]);
                default:
                    // Taken first: the comments inside the value belong to the value.
                    var own = comments.ToArray();
                    comments.Clear();
                    members.Add(new Member(own, name, readNode(ref reader, json)));
                    lastEnd = reader.BytesConsumed;
                    name = null;
                    break;
            }
        throw new JsonException("The file ends too early.");
    }

    private static Node readNode(ref Utf8JsonReader reader, byte[] json)
    {
        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            return readContainer(ref reader, json);
        var raw = Encoding.UTF8.GetString(reader.ValueSpan);
        return new Value(reader.TokenType == JsonTokenType.String ? $"\"{raw}\"" : raw);
    }

    private static Container merge(Container template, Container values, bool keepUnknown)
    {
        var members = template.Members
            .Select(t => find(values, t.Name) is { } v ? t with { Node = choose(t.Node, v.Node, keepUnknown) } : t);
        if (keepUnknown)
            members = members.Concat(values.Members.Where(v => find(template, v.Name) == null));
        return template with { Members = [.. members] };
    }

    // The names of settings are not case-sensitive in .NET.
    private static Member? find(Container container, string? name) =>
        container.Members.LastOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));

    private static Node choose(Node template, Node value, bool keepUnknown) => (template, value) switch
    {
        (_, Value { Raw: "null" }) => value,
        (Container { IsObject: true } t, Container { IsObject: true } v) => merge(t, v, keepUnknown),
        (Container { IsObject: false }, Container { IsObject: false }) => value,
        (Value, Value) => value,
        // The template has no value of its own, so it does not say which kind it expects.
        (Value { Raw: "null" }, _) => value,
        _ => template
    };

    private static void writeNode(StringBuilder text, Node node, string indent, string newLine)
    {
        if (node is not Container container)
        {
            text.Append(((Value)node).Raw);
            return;
        }
        var (open, close) = container.IsObject ? ('{', '}') : ('[', ']');
        text.Append(open);
        if (container.Members.Length + container.LastComments.Length > 0)
        {
            var inner = indent + Indent;
            text.Append(newLine);
            for (var i = 0; i < container.Members.Length; i++)
            {
                var member = container.Members[i];
                writeComments(text, member.Comments, inner, newLine);
                text.Append(inner);
                if (member.Name != null)
                    text.Append('"').Append(JsonEncodedText.Encode(member.Name, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping)).Append("\": ");
                writeNode(text, member.Node, inner, newLine);
                text.Append(i < container.Members.Length - 1 ? "," : "");
                if (member.LineComment != null)
                    text.Append(" // ").Append(member.LineComment.Trim());
                text.Append(newLine);
            }
            writeComments(text, container.LastComments, inner, newLine);
            text.Append(indent);
        }
        text.Append(close);
    }

    private static void writeComments(StringBuilder text, string[] comments, string indent, string newLine)
    {
        foreach (var comment in comments)
        {
            var lines = comment.ReplaceLineEndings("\n").Split('\n');
            if (lines.Length == 1)
                text.Append(indent).Append("// ").Append(comment.Trim());
            else
                text.Append(indent).Append("/*").AppendJoin(newLine, lines).Append("*/");
            text.Append(newLine);
        }
    }

    private abstract record Node;

    private sealed record Value(string Raw) : Node;

    private sealed record Container(bool IsObject, Member[] Members, string[] LastComments) : Node;

    private sealed record Member(string[] Comments, string? Name, Node Node, string? LineComment = null);
}
