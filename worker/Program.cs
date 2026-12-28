using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KyoshinMonitorLib;
using KyoshinMonitorLib.SkiaImages;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

string mpkPath = Path.Combine(AppContext.BaseDirectory, "ShindoObsPoints.mpk.lz4");
if (!File.Exists(mpkPath))
{
    mpkPath = Path.Combine(Directory.GetCurrentDirectory(), "ShindoObsPoints.mpk.lz4");
}

if (!File.Exists(mpkPath))
{
    throw new FileNotFoundException(
        "ShindoObsPoints.mpk.lz4 が見つかりません。worker フォルダに配置してください。",
        mpkPath);
}

var observationPoints = ObservationPoint.LoadFromMpk(mpkPath, usingLz4: true);
var api = new WebApi();

var latestLock = new object();
object latestPayload = new
{
    updatedAt = (string?)null,
    stations = new List<object>()
};
DateTimeOffset? latestAt = null;
string? lastError = null;
