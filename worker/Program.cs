using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using KyoshinMonitorLib;
using KyoshinMonitorLib.SkiaImages;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var mpkPath = Path.Combine(AppContext.BaseDirectory, "ShindoObsPoints.mpk.lz4");
if (!File.Exists(mpkPath))
{
    // During dotnet run, content may be in the project directory.
    mpkPath = Path.Combine(Directory.GetCurrentDirectory(), "ShindoObsPoints.mpk.lz4");
}
if (!File.Exists(mpkPath))
    throw new FileNotFoundException("ShindoObsPoints.mpk.lz4 が見つかりません。worker フォルダに配置してください。", mpkPath);

var observationPoints = ObservationPoint.LoadFromMpk(mpkPath, usingLz4: true);
var api = new WebApi();

var gate = new SemaphoreSlim(1, 1);
object latestLock = new();
object? latest = null;
DateTimeOffset? latestAt = null;
string? lastError = null;
int latestCount = 0;
bool busy = false;

app.MapGet("/", () =>
{
    lock (latestLock)
    {
        return Results.Json(new
        {
            ok = true,
