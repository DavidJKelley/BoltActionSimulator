using System.Threading.RateLimiting;
using BoltAction.Core.Online;
using Microsoft.AspNetCore.HttpOverrides;

namespace BoltAction.Api;

/// <summary>The web API for play over the internet. Everything it does is in Lobby; this only maps the addresses.</summary>
public static class Program
{
    /// <summary>Starts the server.</summary>
    public static void Main(string[] args) => Build(args).Run();

    /// <summary>Makes the server with its addresses. The tests call this with a clock of their own.</summary>
    public static WebApplication Build(string[] args, TimeProvider? time = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        var hold = TimeSpan.FromSeconds(builder.Configuration.GetValue("HoldSeconds", 20.0));
        var perMinute = builder.Configuration.GetValue("RequestsPerMinute", 1200);
        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 4 * Protocol.MaxFile);
        builder.Services.AddSingleton(time ?? TimeProvider.System);
        builder.Services.AddSingleton(s => new Store(builder.Configuration["StoreFolder"] ?? Store.DefaultFolder, s.GetRequiredService<ILogger<Store>>()));
        builder.Services.AddSingleton<Lobby>();
        builder.Services.AddSingleton(s => new ResultPool(s.GetRequiredService<Store>(), builder.Configuration["ResultsKey"]));
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c =>
            {
                var from = c.Connection.RemoteIpAddress?.ToString() ?? "";
                // New ids and guesses at codes are rare in earnest
                var rare = HttpMethods.IsPost(c.Request.Method) && c.Request.Path == "/api/players" || c.Request.Path.StartsWithSegments("/api/invites");
                // Results that waited may come many at a time, and must not keep anybody from playing
                var results = c.Request.Path == "/api/results";
                return RateLimitPartition.GetFixedWindowLimiter((rare ? "rare " : results ? "results " : "") + from, _ => new() { PermitLimit = rare || results ? 30 : perMinute, Window = TimeSpan.FromMinutes(1) });
            });
        });
        // Azure's front end passes requests on; the player's own address is in a header that only it can set last
        var azure = Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") is not null;
        if (azure)
            builder.Services.Configure<ForwardedHeadersOptions>(o =>
            {
                o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                o.KnownIPNetworks.Clear();
                o.KnownProxies.Clear();
            });

        var app = builder.Build();
        app.Services.GetRequiredService<Lobby>(); // reads its files now, not at the first call
        app.Services.GetRequiredService<ResultPool>();
        if (azure) app.UseForwardedHeaders().UseHttpsRedirection();
        app.Use(async (c, next) =>
        {
            try { await next(c); }
            catch (Refused r) when (!c.Response.HasStarted)
            {
                c.Response.StatusCode = r.Status;
                await c.Response.WriteAsJsonAsync(new Problem(r.Message));
            }
            catch (OperationCanceledException) when (c.RequestAborted.IsCancellationRequested) { } // the game asked again, or closed
        });
        app.UseRateLimiter();

        app.MapGet("/", () => "Bolt Action API is running.");
        var api = app.MapGroup("/api");
        api.MapPost("/players", (Lobby l) => l.Register());
        api.MapPost("/invites", (GameOffer o, HttpRequest r, Lobby l) => l.Invite(Who(r, l), o));
        api.MapGet("/invites/{code}", (string code, HttpRequest r, Lobby l) => { Who(r, l); return l.Look(code); });
        api.MapPost("/invites/{code}/join", (string code, JoinRequest j, HttpRequest r, Lobby l) => l.Join(Who(r, l), code, j));
        api.MapPost("/available", (GameOffer o, HttpRequest r, Lobby l) => l.Available(Who(r, l), o));
        api.MapGet("/matches", (HttpRequest r, Lobby l) => l.Matches(Who(r, l)));
        api.MapGet("/matches/{id}", (string id, int have, int waitingFor, int version, HttpRequest r, Lobby l, CancellationToken cancel) => l.Poll(Who(r, l), id, have, waitingFor, version, hold, cancel));
        api.MapGet("/matches/{id}/setup", (string id, HttpRequest r, Lobby l) => l.Setup(Who(r, l), id));
        api.MapPost("/matches/{id}/decisions", (string id, MovePost m, HttpRequest r, Lobby l) => l.Decide(Who(r, l), id, m));
        api.MapPost("/matches/{id}/leave", (string id, HttpRequest r, Lobby l) => { l.Leave(Who(r, l), id); return Results.Ok(new { }); });
        api.MapPost("/matches/{id}/claim", (string id, HttpRequest r, Lobby l) => { l.Claim(Who(r, l), id); return Results.Ok(new { }); });
        api.MapPost("/matches/{id}/finish", (string id, FinishPost f, HttpRequest r, Lobby l) => { l.Finish(Who(r, l), id, f.Winner); return Results.Ok(new { }); });
        // Shared results come without a player's id, and nothing here notes who sent them
        api.MapPost("/results", async (HttpRequest r, ResultPool s, CancellationToken cancel) =>
        {
            if (r.ContentLength is null or > ResultPool.MaxLength) throw new Refused(413, "The result is too large.");
            using var text = new StreamReader(r.Body);
            s.Add(await text.ReadToEndAsync(cancel));
            return Results.Ok(new { });
        });
        api.MapGet("/results/totals", (ResultPool s) => s.Totals());
        api.MapGet("/results", (HttpRequest r, ResultPool s) => s.All(r.Headers.Authorization));
        return app;
    }

    private static string Who(HttpRequest r, Lobby l) => l.Who(r.Headers.Authorization);
}
