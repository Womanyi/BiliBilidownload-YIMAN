using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LianyinBiliDown.Models;

namespace LianyinBiliDown.Services;

/// <summary>用当前 Windows 用户的 DPAPI 保护登录 Cookie，不落盘明文。</summary>
public static class Dpapi
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob pDataIn, string? szDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static byte[] Protect(byte[] plain)
    {
        var input = new DataBlob { cbData = plain.Length, pbData = Marshal.AllocHGlobal(plain.Length) };
        try
        {
            Marshal.Copy(plain, 0, input.pbData, plain.Length);
            if (!CryptProtectData(ref input, "LianyinBiliDown", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var output))
                throw new InvalidOperationException("DPAPI protect failed: " + Marshal.GetLastWin32Error());
            try
            {
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally { LocalFree(output.pbData); }
        }
        finally { Marshal.FreeHGlobal(input.pbData); }
    }

    public static byte[] Unprotect(byte[] cipher)
    {
        var input = new DataBlob { cbData = cipher.Length, pbData = Marshal.AllocHGlobal(cipher.Length) };
        try
        {
            Marshal.Copy(cipher, 0, input.pbData, cipher.Length);
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var output))
                throw new InvalidOperationException("DPAPI unprotect failed: " + Marshal.GetLastWin32Error());
            try
            {
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally { LocalFree(output.pbData); }
        }
        finally { Marshal.FreeHGlobal(input.pbData); }
    }
}

public static class CookieParser
{
    private static readonly Regex PairRegex = new(@"([A-Za-z0-9_\-.]+)=([^;\r\n]*)", RegexOptions.Compiled);

    public static string Normalize(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (raw.Contains("# Netscape", StringComparison.OrdinalIgnoreCase) || raw.Contains("#HttpOnly_", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var rawLine in raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.TrimStart('\uFEFF');
                if (line.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase)) line = line["#HttpOnly_".Length..];
                if (line.StartsWith("#")) continue;
                var parts = line.Split('\t');
                if (parts.Length >= 7)
                {
                    var name = parts[5].Trim();
                    var value = parts[6].Trim();
                    if (name.Length > 0 && !dict.ContainsKey(name)) dict[name] = value;
                }
            }
        }
        else
        {
            var text = raw.Trim();
            if (text.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase)) text = text["Cookie:".Length..];
            foreach (Match m in PairRegex.Matches(text))
            {
                var name = m.Groups[1].Value.Trim();
                var value = m.Groups[2].Value.Trim();
                if (name.Equals("Cookie", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Length == 0 || value.Length == 0) continue;
                if (!dict.ContainsKey(name)) dict[name] = value;
            }
        }
        // 只需要 B 站域相关 Cookie；SESSDATA 是登录态的关键
        var ordered = new[] { "SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5", "sid", "buvid3", "buvid4", "b_nut", "b_lsid", "_uuid", "buvid_fp", "CURRENT_FNVAL" };
        var sb = new StringBuilder();
        foreach (var key in ordered)
        {
            if (dict.TryGetValue(key, out var val) && val.Length > 0)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(key).Append('=').Append(val);
            }
        }
        if (!dict.ContainsKey("SESSDATA")) return "";
        return sb.ToString();
    }

    public static string BuildFromPairs(IEnumerable<KeyValuePair<string, string>> pairs)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in pairs)
        {
            if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value)) continue;
            dict[kv.Key] = kv.Value;
        }
        if (!dict.ContainsKey("SESSDATA")) return "";
        return string.Join("; ", dict.Select(kv => $"{kv.Key}={kv.Value}"));
    }
}

public sealed class CredentialStore
{
    private sealed class Record
    {
        public string Cookie { get; set; } = "";
        public string UserName { get; set; } = "";
        public DateTimeOffset SavedAt { get; set; }
    }

    public string CookieHeader { get; private set; } = "";
    public string SavedUserName { get; private set; } = "";
    public DateTimeOffset SavedAt { get; private set; }
    public bool HasCookie => !string.IsNullOrWhiteSpace(CookieHeader);

    public void Load()
    {
        CookieHeader = "";
        SavedUserName = "";
        SavedAt = default;
        try
        {
            if (!File.Exists(AppPaths.CredentialFile)) return;
            var raw = File.ReadAllBytes(AppPaths.CredentialFile);
            if (raw.Length < 4) return;
            var plain = Dpapi.Unprotect(raw[4..]);
            if (Encoding.ASCII.GetString(raw, 0, 4) != "LBD1") return;
            var rec = JsonSerializer.Deserialize<Record>(plain);
            if (rec is not null)
            {
                CookieHeader = rec.Cookie;
                SavedUserName = rec.UserName;
                SavedAt = rec.SavedAt;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("credentials load: " + ex.Message);
            CookieHeader = "";
        }
    }

    public void Save(string cookie, string userName)
    {
        CookieHeader = cookie;
        SavedUserName = userName;
        SavedAt = DateTimeOffset.Now;
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            var rec = new Record { Cookie = cookie, UserName = userName, SavedAt = SavedAt };
            var plain = JsonSerializer.SerializeToUtf8Bytes(rec);
            var cipher = Dpapi.Protect(plain);
            var data = new byte[4 + cipher.Length];
            Encoding.ASCII.GetBytes("LBD1", 0, 4, data, 0);
            Buffer.BlockCopy(cipher, 0, data, 4, cipher.Length);
            var tmp = AppPaths.CredentialFile + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, AppPaths.CredentialFile, true);
        }
        catch (Exception ex) { AppLog.Warn("credentials save: " + ex.Message); }
    }

    public void Clear()
    {
        CookieHeader = "";
        SavedUserName = "";
        SavedAt = default;
        try { if (File.Exists(AppPaths.CredentialFile)) File.Delete(AppPaths.CredentialFile); } catch { }
    }
}
