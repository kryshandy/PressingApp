using System.Net;
using Pressing.Core.Hosting;

namespace Pressing.Tests.Unit;

/// <summary>Lecture de l'API locale de ngrok (faux serveur local : aucun tunnel réel n'est ouvert).</summary>
public class NgrokApiTests
{
    private const string Sample = """
        {"tunnels":[{"name":"command_line","ID":"abc","uri":"/api/tunnels/command_line","public_url":"https://abcd.ngrok-free.app",
        "proto":"https","config":{"addr":"http://localhost:5180","inspect":true},"metrics":{}}],"uri":"/api/tunnels"}
        """;

    [Fact]
    public void Lit_l_adresse_publique_https()
    {
        Assert.Equal("https://abcd.ngrok-free.app", NgrokApi.ParsePublicUrl(Sample));
        Assert.Equal("https://abcd.ngrok-free.app", NgrokApi.ParsePublicUrl(Sample, 5180));
    }

    [Fact]
    public void Prefere_https_et_ignore_un_tunnel_vers_un_autre_port()
    {
        string json = """
            {"tunnels":[
              {"public_url":"http://a.ngrok-free.app","proto":"http","config":{"addr":"http://localhost:5180"}},
              {"public_url":"https://autre.ngrok-free.app/","proto":"https","config":{"addr":"http://localhost:8080"}},
              {"public_url":"https://bon.ngrok-free.app/","proto":"https","config":{"addr":"http://localhost:5180"}}]}
            """;
        Assert.Equal("https://bon.ngrok-free.app", NgrokApi.ParsePublicUrl(json, 5180));
        Assert.Equal("https://autre.ngrok-free.app", NgrokApi.ParsePublicUrl(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pas du json")]
    [InlineData("{}")]
    [InlineData("{\"tunnels\":[]}")]
    [InlineData("{\"tunnels\":[{\"proto\":\"https\"}]}")]
    [InlineData("{\"tunnels\":[{\"public_url\":\"http://x.ngrok.io\",\"proto\":\"http\"}]}")]
    public void Reponse_sans_adresse_https_donne_null(string? json) => Assert.Null(NgrokApi.ParsePublicUrl(json));

    [Fact]
    public async Task Attend_que_ngrok_publie_le_tunnel_via_un_faux_serveur_local()
    {
        int port = FreePort();
        using HttpListener listener = new();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        int calls = 0;
        Task server = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync(); }
                catch { break; }

                // Les deux premiers appels : ngrok démarre encore (aucun tunnel) ; ensuite, le tunnel apparaît.
                string body = Interlocked.Increment(ref calls) <= 2 ? "{\"tunnels\":[]}" : Sample;
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });

        using HttpClient http = new();
        string? url = await NgrokApi.WaitForPublicUrlAsync(http, $"http://127.0.0.1:{port}", TimeSpan.FromSeconds(15), 5180);
        listener.Stop();
        await server;

        Assert.Equal("https://abcd.ngrok-free.app", url);
        Assert.True(calls >= 3);
    }

    [Fact]
    public async Task Abandonne_au_delai_ou_si_ngrok_s_est_arrete()
    {
        using HttpClient http = new();
        // Rien n'écoute sur ce port : délai court, aucune adresse.
        string? none = await NgrokApi.WaitForPublicUrlAsync(http, $"http://127.0.0.1:{FreePort()}", TimeSpan.FromMilliseconds(900));
        Assert.Null(none);

        // Processus ngrok déjà terminé : on n'attend pas le délai complet.
        DateTime start = DateTime.UtcNow;
        string? exited = await NgrokApi.WaitForPublicUrlAsync(http, $"http://127.0.0.1:{FreePort()}", TimeSpan.FromSeconds(30), null, () => true);
        Assert.Null(exited);
        Assert.True(DateTime.UtcNow - start < TimeSpan.FromSeconds(10));
    }

    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}
