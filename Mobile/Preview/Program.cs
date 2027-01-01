using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using BoltAction.Mobile;

// Shows the phone game in a browser on this PC. Arguments: the port, and the folder for the game's files.
var port = args.Length > 0 ? args[0] : "5178";
var folder = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "BoltActionPhone");
Directory.CreateDirectory(folder);
var web = Path.Combine(Folder.Here(), "..", "Game", "Web");
var scene = Path.Combine(Folder.Here(), "..", "..", "BoltAction.App", "Splash", "scene.jpg");
var phone = new Phone();
Bridge.Start(phone, folder);

var server = new HttpListener();
server.Prefixes.Add($"http://localhost:{port}/");
server.Start();
Console.WriteLine($"The phone game is at http://localhost:{port}/");
while (true)
{
    var c = await server.GetContextAsync();
    _ = Task.Run(async () =>
    {
        try { await Answer(c); }
        catch (Exception ex) when (ex is HttpListenerException or IOException or InvalidOperationException) { }
        finally { try { c.Response.Close(); } catch (Exception) { } }
    });
}

async Task Answer(HttpListenerContext c)
{
    switch (c.Request.Url!.AbsolutePath)
    {
        case "/in":
            using (var r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) Bridge.Receive(await r.ReadToEndAsync());
            break;
        case "/out":
            // One page at a time: a new one takes over
            var mine = new BlockingCollection<string>();
            phone.Out = mine;
            c.Response.ContentType = "text/event-stream";
            c.Response.SendChunked = true;
            await c.Response.OutputStream.WriteAsync(": hello\n\n"u8.ToArray());
            await c.Response.OutputStream.FlushAsync();
            foreach (var m in mine.GetConsumingEnumerable())
            {
                await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes($"data: {m}\n\n"));
                await c.Response.OutputStream.FlushAsync();
            }
            break;
        case var path:
            var name = path == "/" ? "index.html" : Path.GetFileName(path);
            var file = name == "scene.jpg" ? scene : Path.Combine(web, name);
            if (!File.Exists(file)) { c.Response.StatusCode = 404; break; }
            c.Response.ContentType = Path.GetExtension(name) switch { ".html" => "text/html", ".css" => "text/css", ".js" => "text/javascript", _ => "image/jpeg" };
            c.Response.Headers["Cache-Control"] = "no-store";
            await c.Response.OutputStream.WriteAsync(await File.ReadAllBytesAsync(file));
            break;
    }
}

/// <summary>Finds the folder of this project, wherever it was built to.</summary>
internal static class Folder { public static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!; }

/// <summary>Stands in for the phone: messages go to the browser, and the rest is written to the console.</summary>
internal sealed class Phone : IPhone
{
    /// <summary>The messages that wait for the page.</summary>
    public BlockingCollection<string> Out = [];
    /// <summary>Passes messages to the page.</summary>
    public void Post(string json) => Out.Add(json);
    /// <summary>Says which file would be shared.</summary>
    public void Share(string path) => Console.WriteLine($"share {path}");
    /// <summary>Says which link would be opened.</summary>
    public void OpenLink(string address) => Console.WriteLine($"open {address}");
    /// <summary>Says what would be copied.</summary>
    public void Copy(string text) => Console.WriteLine($"copy {text}");
    /// <summary>Says whether the screen would stay on.</summary>
    public void KeepAwake(bool on) => Console.WriteLine($"awake {on}");
    /// <summary>Says that the player left.</summary>
    public void Leave() => Console.WriteLine("leave");
}
