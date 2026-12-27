using System.Security.Cryptography;
using System.Text;

namespace LianyinBiliDown.Services;

/// <summary>B 站 WBI 签名（公开的 mixin key 重排 + MD5 规则）。</summary>
public static class WbiSigner
{
    private static readonly int[] MixinTable =
    {
        46, 47, 18, 2, 53, 8, 23, 32, 15, 50, 10, 31, 58, 3, 45, 35,
        27, 43, 5, 49, 33, 9, 42, 19, 29, 28, 14, 39, 12, 38, 41, 13,
        37, 48, 7, 16, 24, 55, 40, 61, 26, 17, 0, 1, 60, 51, 30, 4,
        22, 25, 54, 21, 56, 59, 6, 63, 57, 62, 11, 36, 20, 34, 44, 52
    };

    public static string GetMixinKey(string imgKey, string subKey)
    {
        var orig = imgKey + subKey;
        var sb = new StringBuilder(32);
        foreach (var i in MixinTable)
        {
            if (i < orig.Length) sb.Append(orig[i]);
            if (sb.Length == 32) break;
        }
        return sb.ToString();
    }

    private static string Encode(string value)
    {
        return Uri.EscapeDataString(value)
            .Replace("!", "%21")
            .Replace("'", "%27")
            .Replace("(", "%28")
            .Replace(")", "%29")
            .Replace("*", "%2A");
    }

    public static string Sign(string url, IDictionary<string, string> parameters, string mixinKey, long? wts = null)
    {
        var p = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in parameters)
        {
            if (kv.Value is null) continue;
            p[kv.Key] = kv.Value.Replace("!", "").Replace("'", "").Replace("(", "").Replace(")", "").Replace("*", "");
        }
        p["wts"] = (wts ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToString();
        var query = string.Join("&", p.Select(kv => $"{Encode(kv.Key)}={Encode(kv.Value)}"));
        var wRid = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(query + mixinKey))).ToLowerInvariant();
        return url + "?" + query + "&w_rid=" + wRid;
    }
}
