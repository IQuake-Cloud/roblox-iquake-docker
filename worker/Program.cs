using System.Globalization;
using KyoshinMonitorLib;
using KyoshinMonitorLib.SkiaImages;
using KyoshinMonitorLib.UrlGenerator;

Console.WriteLine("[KYOSHIN] process starting");

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var mpkPath = Path.Combine(AppContext.BaseDirectory, "ShindoObsPoints.mpk.lz4");
if (!File.Exists(mpkPath))
    mpkPath = Path.Combine(Directory.GetCurrentDirectory(), "ShindoObsPoints.mpk.lz4");

if (!File.Exists(mpkPath))
    throw new FileNotFoundException("ShindoObsPoints.mpk.lz4 が見つかりません", mpkPath);

Console.WriteLine($"[KYOSHIN] MPK found: {mpkPath}");
var observationPoints = ObservationPoint.LoadFromMpk(mpkPath, true);
Console.WriteLine($"[KYOSHIN] observation points loaded: {observationPoints.Count()}");
var api = new WebApi();

object sync = new();
object? latest = null;
DateTimeOffset? updatedAt = null;
string? lastError = null;
int stationCount = 0;

app.MapGet("/", () =>
{
    lock (sync)
        return Results.Json(new { ok = true, worker = "kyoshin-private-worker", status = latest == null ? "starting" : "available", stationCount, updatedAt, lastError });
});

app.MapGet("/health", () => Results.Ok(new { ok = true }));

app.MapGet("/api/realtime-intensity", () =>
{
    lock (sync)
    {
        if (latest == null)
            return Results.Json(new { ok = false, error = lastError ?? "まだデータを取得できていません", stations = Array.Empty<object>() }, statusCode: 503);
        return Results.Json(latest);
    }
});

// Start polling immediately, then every five seconds.
_ = Task.Run(async () =>
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
    var first = true;
    while (first || await timer.WaitForNextTickAsync())
    {
        first = false;
        try
        {
            var targetTime = DateTime.SpecifyKind(DateTime.UtcNow.AddHours(9).AddSeconds(-2), DateTimeKind.Unspecified);
            Console.WriteLine($"[KYOSHIN] requesting image time {targetTime:yyyyMMddHHmmss}");
            var parseResult = await api.ParseScaleFromParameterAsync(observationPoints, targetTime, RealtimeDataType.Shindo, false);
            if (parseResult.Data == null)
                throw new Exception($"強震モニタ画像の取得・解析に失敗しました (HTTP {(int)parseResult.StatusCode})");

            var stations = new List<object>();
            foreach (var item in parseResult.Data)
            {
                var point = item.ObservationPoint;
                if (point == null || point.IsSuspended || point.Point == null) continue;
                var intensityValue = item.GetResultToIntensity();
                if (intensityValue is not double intensity ||
                    !double.IsFinite(intensity) || intensity < -2 || intensity > 8) continue;
                stations.Add(new
                {
                    network = point.Type.ToString(), code = point.Code, intensity,
                    name = point.Name, region = point.Region,
                    latitude = point.Location.Latitude, longitude = point.Location.Longitude,
                    pixelX = point.Point.Value.X, pixelY = point.Point.Value.Y
                });
            }
            var now = DateTimeOffset.Now;
            var payload = new { updatedAt = now.ToString("O", CultureInfo.InvariantCulture), stations };
            lock (sync) { latest = payload; updatedAt = now; stationCount = stations.Count; lastError = null; }
            Console.WriteLine($"[KYOSHIN] update succeeded: stations={stations.Count}");
        }
        catch (Exception ex)
        {
            lock (sync) lastError = ex.Message;
            Console.Error.WriteLine("[KYOSHIN][POLL ERROR] " + ex);
        }
    }
});

Console.WriteLine("[KYOSHIN] starting HTTP listener at http://127.0.0.1:3100");
app.Run("http://127.0.0.1:3100");
