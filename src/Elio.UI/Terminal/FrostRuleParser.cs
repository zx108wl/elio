using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Elio.Core;

namespace Elio.UI.Terminal;

/// <summary>Compile the entire ordered list before a scheme can replace the one on screen.</summary>
internal static class FrostRuleParser
{
    private const int MaxRules = 128;
    private const int MaxLength = 512;

    internal static IReadOnlyList<(Regex Pattern, uint Color)> Parse(JsonElement rules, FrostPalette palette)
    {
        if (rules.ValueKind != JsonValueKind.Array || rules.GetArrayLength() > MaxRules)
            throw new InvalidDataException(L.T("Use a rules array with at most {0} entries.", MaxRules));

        var result = new (Regex Pattern, uint Color)[rules.GetArrayLength()];
        int index = 0;
        foreach (JsonElement rule in rules.EnumerateArray())
        {
            result[index] = ParseRule(rule, index + 1, palette);
            index++;
        }
        return result;
    }

    private static (Regex Pattern, uint Color) ParseRule(JsonElement rule, int number, FrostPalette palette)
    {
        InvalidDataException BadRule() => new(L.T("Rule {0} needs exactly one keyword or regex, a color and optionally a boolean caseSensitive.", number));
        if (rule.ValueKind != JsonValueKind.Object) throw BadRule();
        var fields = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty field in rule.EnumerateObject())
        {
            if (field.Name is not ("keyword" or "regex" or "color" or "caseSensitive") || !fields.Add(field.Name))
                throw new InvalidDataException(L.T("Rule {0} has an unknown or repeated field: {1}.", number, field.Name));
        }

        bool literal = rule.TryGetProperty("keyword", out JsonElement keyword);
        if (literal == rule.TryGetProperty("regex", out JsonElement regex)) throw BadRule();
        JsonElement expression = literal ? keyword : regex;
        if (expression.ValueKind != JsonValueKind.String || !rule.TryGetProperty("color", out JsonElement color)
            || color.ValueKind != JsonValueKind.String) throw BadRule();
        string text = expression.GetString()!;
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength)
            throw new InvalidDataException(L.T("Rule {0} needs nonblank text up to {1} characters long.", number, MaxLength));

        var options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        if (rule.TryGetProperty("caseSensitive", out JsonElement matchCase)
            && matchCase.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw BadRule();
        if (matchCase.ValueKind != JsonValueKind.True) options |= RegexOptions.IgnoreCase;
        uint rgb = Color(color.GetString()!, number, palette);
        try
        {
            return (new Regex(literal ? Literal(text) : text, options, TimeSpan.FromMilliseconds(25)), rgb);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException(L.T("Rule {0} has an invalid or unsupported pattern: {1}", number, ex.Message), ex);
        }
    }

    private static uint Color(string value, int number, FrostPalette palette)
    {
        if (value.Length == 7 && value[0] == '#' &&
            uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb)) return rgb;
        return value switch
        {
            "user" => palette.User, "host" => palette.Host, "path" => palette.Path, "sign" => palette.Sign,
            "error" => palette.Error, "warning" => palette.Warning, "success" => palette.Success,
            "address" => palette.Address, "hardware" => palette.Hardware, "service" => palette.Service,
            _ => throw new InvalidDataException(L.T("Rule {0} needs a #RRGGBB color or a palette key.", number))
        };
    }

    // A Han character can occupy two grid cells, with a blank in the second. The preview has no padding.
    private static string Literal(string text)
    {
        string escaped = Regex.Escape(text);
        StringBuilder? padded = null;
        int start = 0;
        for (int i = 0; i < escaped.Length - 1; i++)
        {
            if (escaped[i] is not (>= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF')) continue;
            padded ??= new StringBuilder();
            padded.Append(escaped, start, i + 1 - start).Append(" ?");
            start = i + 1;
        }
        return padded?.Append(escaped, start, escaped.Length - start).ToString() ?? escaped;
    }
}
