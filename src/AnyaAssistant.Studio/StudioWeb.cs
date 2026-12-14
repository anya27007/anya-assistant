using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Vosk;

namespace AnyaAssistant.Studio;

public static class StudioWeb
{
    public static string Error(Exception e) => e switch
    {
        OperationCanceledException => "Запрос отменён или истекло время ожидания.",
        HttpRequestException => "Проверьте Ollama и модель gpt-oss:20b. Команды «время» и «открой» работают без модели.",
        IOException or ArgumentException or InvalidOperationException => e.Message,
        _ => "Ошибка обработки запроса. Проверьте настройки и повторите."
    };

    public static WebApplication Create(string? workspace = null, string? data = null)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.Listen(IPAddress.Loopback, 0);
            o.Limits.MaxRequestBodySize = 1_100_000;
        });
        builder.Services.AddSingleton(_ => new StudioSession(data, workspace));
        builder.Services.AddSingleton<Voice>();
        var app = builder.Build();
        if (data == null)
            app.Lifetime.ApplicationStarted.Register(() =>
            {
                _ = Task.Run(() => app.Services.GetRequiredService<StudioSession>().Warmup(app.Lifetime.ApplicationStopping));
            });
        var pending = new ConcurrentDictionary<Guid, TaskCompletionSource<bool>>();
        app.Use(async (ctx, next) =>
        {
            var req = ctx.Request;
            var host = $"127.0.0.1:{ctx.Connection.LocalPort}";
            if (req.Host.Value != host || (req.Method == "POST" && req.Headers.Origin != $"http://{host}")
                || (req.Path.StartsWithSegments("/api") && req.Headers["X-Anya"] != "studio"))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'";
            await next();
        });
        foreach (var file in new[] { "index.html", "styles.css", "app.js", "pcm.js", "orb.js" })
        {
            var type = file.EndsWith(".css") ? "text/css" : file.EndsWith(".js") ? "text/javascript" : "text/html";
            app.MapGet(file == "index.html" ? "/" : "/" + file, () =>
                Results.Stream(typeof(StudioWeb).Assembly.GetManifestResourceStream("AnyaAssistant.Studio.WebUI." + file)!, type + "; charset=utf-8"));
        }
        app.MapGet("/api/phase", (StudioSession s) => Results.Json(new { s.Phase }));
        app.MapPost("/api/speak", (Question q) =>
        {
            if (!OperatingSystem.IsWindows() || q.Text is not { Length: > 0 and <= 600 }) return Results.BadRequest();
            try { return Results.Bytes(Speaker.Render(q.Text), "application/octet-stream"); }
            catch (Exception) { return Results.StatusCode(503); }
        });
        app.MapGet("/api/state", async (StudioSession s, Voice v) => Results.Json(new
        {
            s.Phase, s.User, s.Chats, s.Workspace, s.Tools, s.History, s.UndoPath, online = await s.Online(), voice = v.Available, model = StudioSession.Model
        }));
        app.MapPost("/api/decision", (Decision answer) =>
            pending.TryRemove(answer.Id, out var tcs) && tcs.TrySetResult(answer.Allow) ? Results.Ok() : Results.NotFound());
        app.MapPost("/api/ask", async (HttpContext ctx, Question question, StudioSession session) =>
        {
            var ct = ctx.RequestAborted;
            ctx.Response.ContentType = "application/x-ndjson";
            async Task Emit(object message)
            {
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(message, JsonSerializerOptions.Web) + "\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
            async Task<bool> Confirm(string prompt)
            {
                var id = Guid.NewGuid();
                var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                pending[id] = source;
                try
                {
                    await Emit(new { type = "confirm", id, prompt });
                    return await source.Task.WaitAsync(TimeSpan.FromMinutes(4), ct);
                }
                catch (TimeoutException) { return false; }
                finally { pending.TryRemove(id, out _); }
            }
            try
            {
                var result = await session.Ask(question.Text ?? "", Confirm, ct, part => Emit(new { type = "delta", text = part }));
                await Emit(new { type = "reply", result.Text, result.Actions });
            }
            catch (Exception e) when (!ct.IsCancellationRequested) { await Emit(new { type = "error", text = Error(e) }); }
        });
        app.MapPost("/api/voice", async (HttpRequest request, Voice voice) =>
        {
            if (!voice.Available) return Results.BadRequest();
            using var audio = new MemoryStream();
            await request.Body.CopyToAsync(audio, request.HttpContext.RequestAborted);
            return Results.Json(new { text = voice.Transcribe(audio.ToArray()) });
        });
        return app;
    }
    public record Question(string? Text);
    public record Decision(Guid Id, bool Allow);
}

public sealed class Voice : IDisposable
{
    private static readonly string PathToModel = Path.Combine(AppContext.BaseDirectory, "vosk-model-small-ru-0.22");
    private readonly Lazy<Model> _model = new(() =>
    {
        Vosk.Vosk.SetLogLevel(-1);
        return new Model(PathToModel);
    });
    public bool Available => Directory.Exists(PathToModel);
    public string Transcribe(byte[] audio)
    {
        using var recognizer = new VoskRecognizer(_model.Value, 16000f);
        var words = new List<string>();
        void Read(string json)
        {
            using var doc = JsonDocument.Parse(json);
            words.Add(doc.RootElement.GetProperty("text").GetString() ?? "");
        }
        foreach (var chunk in audio.Chunk(8000))
            if (recognizer.AcceptWaveform(chunk, chunk.Length)) Read(recognizer.Result());
        Read(recognizer.FinalResult());
        return string.Join(' ', words).Trim();
    }
    public void Dispose() { if (_model.IsValueCreated) _model.Value.Dispose(); }
}
