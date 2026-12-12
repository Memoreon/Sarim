using FocusGuard.Core.Http;

namespace FocusGuard.Service.Http;

/// <summary>Loads the shared extension token from disk, creating a new one if missing or malformed.</summary>
public sealed class AuthTokenStore
{
    private const int MinimumLength = 43;

    public AuthTokenStore(string path)
    {
        Path = path;
        Token = LoadOrCreate(path);
    }

    public string Path { get; }
    public string Token { get; }

    private static string LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path).Trim();
            if (existing.Length >= MinimumLength && existing.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                return existing;
        }

        var token = AuthToken.Generate();
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, token);
        File.Move(temp, path, overwrite: true);
        return token;
    }
}
