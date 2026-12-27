namespace Cuebot.Core.Transfer.Profile;

/// <summary>Tells from its name that a field, header, query parameter or variable holds a login, key or private address.</summary>
internal static class SecretNames
{
    /// <summary>Settings of the other bot whose value is a credential: never read, and looked for in all other text.</summary>
    private static readonly HashSet<string> Credentials = new(StringComparer.Ordinal)
    {
        "StreamingPlatformAuthentications", "TwitchAuthenticationMigration", "OBSStudioServerPassword", "SAMMIAPIPassword", "DiscordCustomClientID",
        "DiscordCustomClientSecret", "DiscordCustomBotToken", "StreamfogRemoteKey", "AmazonPollyCustomAccessKey", "AmazonPollyCustomSecretKey",
        "MicrosoftAzureSpeechCustomSubscriptionKey", "ElevenLabsAPIKey", "UberduckAPIKey", "UberduckAPISecret", "VelumStudioToken", "VelumAvatarsToken",
        "GoogleCloudTTSCustomKey", "ResponsiveVoiceCustomAPIKey", "VelumStudioCertificateFingerprint", "VelumAvatarsCertificateFingerprint",
        "TelemetryUserID", "access_token", "refresh_token", "accessToken", "refreshToken", "clientSecret", "authorizationCode",
    };

    /// <summary>Settings that say where a device or program of the streamer is: never read.</summary>
    private static readonly HashSet<string> Addresses = new(StringComparer.Ordinal)
    {
        "OBSStudioServerIP", "OvrStreamServerIP", "VTubeStudioIPAddress", "VeadotubeManualAddress", "WarudoWebSocketAddress", "MeldStudioWebSocketAddress",
        "VelumStudioWebSocketAddress", "VelumAvatarsWebSocketAddress", "DonorDriveCharityURL", "PortName",
    };

    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
    {
        "token", "tokens", "secret", "secrets", "password", "passwd", "passphrase", "passcode", "pwd", "apikey", "accesskey", "secretkey", "privatekey",
        "streamkey", "authkey", "credential", "credentials", "authorization", "auth", "bearer", "signature", "jwt", "oauth", "accesstoken", "authtoken",
        "refreshtoken", "sig", "clientsecret", "apitoken", "sessionid", "cookie",
    };

    private static readonly HashSet<string> KeyWords = new(StringComparer.Ordinal)
    {
        "api", "access", "secret", "private", "stream", "auth", "client", "subscription", "license", "remote", "master", "app", "service", "x",
    };

    public static bool IsCredential(string field) => Credentials.Contains(field) || field.EndsWith("OAuthToken", StringComparison.Ordinal);

    public static bool IsNeverRead(string field) => IsCredential(field) || Addresses.Contains(field);

    /// <summary>For names chosen by people: "apiKey", "X-Auth-Token", "my_password" or just "key", but not "keyword" or "hotkey".</summary>
    public static bool SoundsSecret(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 200) return false;
        string? before = null;
        var count = 0;
        foreach (var word in Split(name))
        {
            count++;
            if (Words.Contains(word) || (word is "key" or "keys" && before is not null && KeyWords.Contains(before))) return true;
            before = word;
        }
        return count == 1 && before == "key";
    }

    /// <summary>The words of a name in lower case: at separators, and where small letters turn into capitals.</summary>
    private static IEnumerable<string> Split(string name)
    {
        var start = 0;
        for (var i = 0; i <= name.Length; i++)
        {
            var end = i == name.Length || !char.IsLetter(name[i]);
            var hump = !end && i > start && char.IsUpper(name[i]) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])));
            if (!end && !hump) continue;
            if (i > start) yield return name[start..i].ToLowerInvariant();
            start = end ? i + 1 : i;
        }
    }
}
