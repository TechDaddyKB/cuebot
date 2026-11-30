#if CUEBOT_UPDATE_PROOF
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using Cuebot.App.ViewModels.Support;
using Cuebot.Core;
using Cuebot.Core.Storage;

namespace Cuebot.App.Updates;

/// <summary>
/// Only in builds for the update proof (CuebotGuardUpdateProof in Directory.Build.targets), never in a release: the updater's
/// requests go to a server on this computer, and a file in the data folder presses the Updates page's buttons.
/// </summary>
public static class UpdateProof
{
    public const string ServerVariable = "CUEBOT_UPDATE_PROOF_SERVER";
    public const string FolderName = "proof";

    /// <summary>Sends every allowed address to the proof's server on this computer. The updater's own rules see the real ones.</summary>
    public static HttpMessageHandler Handler()
    {
        var text = Environment.GetEnvironmentVariable(ServerVariable);
        if (!Uri.TryCreate(text, UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttp || server.Host != "127.0.0.1")
            throw new InvalidOperationException($"{ServerVariable} must be http://127.0.0.1:<port>/.");
        return new ToThisComputer(server);
    }

    private sealed class ToThisComputer(Uri server) : DelegatingHandler(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false })
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var original = request.RequestUri!;
            request.RequestUri = new Uri(server, $"/{original.Host}{original.PathAndQuery}");
            var response = await base.SendAsync(request, cancellationToken);
            request.RequestUri = original;
            response.RequestMessage = request;
            return response;
        }
    }

    /// <summary><c>updates/proof/command</c> holds "number command"; <c>updates/proof/status.json</c> says how things stand.</summary>
    public static void Attach(UpdatesViewModel updates, AppHost host)
    {
        var folder = Path.Combine(Cuebot.Update.UpdatePaths.UpdatesFolder(host.Get<AppPaths>().Shared), FolderName);
        Directory.CreateDirectory(folder);
        var done = "";
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) =>
        {
            try
            {
                var file = Path.Combine(folder, "command");
                if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } text && text != done)
                {
                    done = text;
                    switch (text.Split(' ', 2)[^1])
                    {
                        case "check": updates.CheckNowCommand.Execute(null); break;
                        case "update-now": updates.UpdateNowCommand.Execute(null); break;
                        case "after-stream": updates.AfterStreamCommand.Execute(null); break;
                        case "cancel": updates.CancelUpdateCommand.Execute(null); break;
                        case "go-back-restore": updates.AskGoBackCommand.Execute(null); updates.GoBackAndRestoreCommand.Execute(null); break;
                        case "go-back-keep": updates.AskGoBackCommand.Execute(null); updates.GoBackAndKeepCommand.Execute(null); break;
                        case "show-updates": updates.ShowUpdatesCommand.Execute(null); break;
                    }
                }
                var servers = host.Get<Cuebot.Server.ServerManager>();
                var token = servers.Settings.Api.Token ?? "";
                var status = new Dictionary<string, object?>
                {
                    ["version"] = SemVersion.Current.ToString(), ["pid"] = Environment.ProcessId, ["time"] = DateTimeOffset.UtcNow, ["command"] = done,
                    ["step"] = updates.Step.ToString(), ["status"] = updates.Status, ["installError"] = updates.InstallError, ["manualReason"] = updates.ManualReason,
                    ["notice"] = updates.Notice, ["goBack"] = updates.GoBackVersion, ["goBackError"] = updates.GoBackError, ["feedWarning"] = updates.FeedWarning,
                    ["api"] = servers.Api.IsRunning, ["protector"] = SecretStore.For(host.Get<AppPaths>().Shared).ProtectorName,
                    ["secret"] = token.Length == 0 ? "" : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)))[..16],
                };
                var temp = Path.Combine(folder, "status.tmp");
                File.WriteAllText(temp, JsonSerializer.Serialize(status));
                File.Move(temp, Path.Combine(folder, "status.json"), overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException) { }   // the next tick
        };
        timer.Start();
    }
}
#endif
