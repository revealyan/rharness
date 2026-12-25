using System.Text.Json;

namespace Rharness.Protocol;

/// <summary>
/// camelCase для имён enum: первая группа заглавных букв целиком в нижний регистр —
/// <c>OAuth → "oauth"</c>, <c>ApiKey → "apiKey"</c>, <c>AllowForSession → "allowForSession"</c>.
/// Обычный <see cref="JsonNamingPolicy.CamelCase"/> даёт <c>"oAuth"</c>, а спецификация требует <c>"oauth"</c>;
/// <c>[EnumMember]</c> конвертер enum при заданной политике не учитывает.
/// </summary>
internal sealed class EnumNamingPolicy : JsonNamingPolicy
{
    public override string ConvertName(string name)
    {
        var upper = 0;
        while (upper < name.Length && char.IsUpper(name[upper]))
        {
            upper++;
        }

        return name[..upper].ToLowerInvariant() + name[upper..];
    }
}
