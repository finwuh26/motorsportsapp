using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;
using MotorsportsApp.Services.Updates;

namespace MotorsportsApp.Tests;

public sealed class WorkbenchTests
{
    [Fact]
    public void ReplayUsesOnlyAvailableTimingAtTheSelectedInstant()
    {
        var demo = DemoSession.Create();
        var replay = new Replay(demo);
        var time = demo.Session.DateStart;
        Assert.All(replay.At(time, new HashSet<string>(), new HashSet<string>()).Rows,
            row => Assert.Null(row.LastLap));
        var mid = replay.At(time.AddMinutes(7), new HashSet<string> { "ARD" }, new HashSet<string> { "Vektor" });
        Assert.Equal(Enumerable.Range(1, demo.Drivers.Length).Select(i => (int?)i), mid.Rows.Select(row => row.Position));
        Assert.All(mid.Rows, row => Assert.True(row.LastLap?.CompletedAt <= time.AddMinutes(7)));
        Assert.Single(mid.Rows, row => row.Driver.NameAcronym == "ARD" && row.Favourite);
        Assert.All(mid.Rows.Where(row => row.Driver.TeamName == "Vektor"), row => Assert.True(row.Favourite));
        Assert.All(mid.Messages, message => Assert.True(message.Date <= time.AddMinutes(7)));
        Assert.True(mid.Weather?.Date <= time.AddMinutes(7));
    }

    [Fact]
    public void ReplayCalculatesTyreAgeAcrossPitTransition()
    {
        var demo = DemoSession.Create();
        var start = demo.Laps.First(lap => lap.DriverNumber == 17 && lap.LapNumber == 6).DateStart!.Value;
        var replay = new Replay(demo);
        var empty = new HashSet<string>();
        var prior = replay.At(start.AddSeconds(-.1), empty, empty).Rows.Single(row => row.Driver.DriverNumber == 17);
        var next = replay.At(start, empty, empty).Rows.Single(row => row.Driver.DriverNumber == 17);
        Assert.Equal(("MEDIUM", 4), (prior.Compound, prior.TyreAge));
        Assert.Equal(("HARD", 0), (next.Compound, next.TyreAge));
        Assert.Equal(5, next.LastLap?.LapNumber);
    }

    [Fact]
    public void ExportsDistinguishSampleDataAndNeutralizeSpreadsheetFormulas()
    {
        var demo = DemoSession.Create();
        var row = new TimingRow(new Driver(17, "=CMD()", "A", "Team, \"A\"", null),
            1, null, null, null, null, null, false);
        var csv = Encoding.UTF8.GetString(Export.TimingCsv(demo, demo.Session.DateStart, [row]));
        Assert.Contains("OFFLINE DEMO · SIMULATED", csv);
        Assert.Contains("\"'=CMD()\"", csv);
        Assert.Contains("\"Team, \"\"A\"\"\"", csv);
        var lap = demo.Laps[0];
        var trace = DemoSession.Trace(demo.Drivers[0], lap);
        var telemetry = Encoding.UTF8.GetString(Export.TelemetryCsv(demo, [trace]));
        Assert.Equal(trace.Samples.Length, telemetry.Split('\n').Length - 2);
        using var doc = JsonDocument.Parse(Export.SessionJson(demo, demo.Session.DateStart, trace, null));
        Assert.True(doc.RootElement.GetProperty("session").GetProperty("IsSample").GetBoolean());
    }

    [Fact]
    public async Task UpdateVerificationRejectsTamperingAndDowngrades()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] installer = [1, 2, 3, 4];
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = 1,
            version = "0.3.0",
            payload = "MotorsportsWorkbench-Setup-0.3.0-win-x64.exe",
            size = installer.Length,
            sha256 = Convert.ToHexString(SHA256.HashData(installer))
        });
        var signature = key.SignData(body, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var manifest = UpdateManifest.Read(body, signature, key, new Version("0.2.0"));
        Assert.True(await manifest.MatchesAsync(new MemoryStream(installer), default));
        installer[0] ^= 1;
        Assert.False(await manifest.MatchesAsync(new MemoryStream(installer), default));
        Assert.Throws<InvalidDataException>(() => UpdateManifest.Read(body, signature, key, new Version("0.3.0")));
        body[0] ^= 1;
        Assert.Throws<InvalidDataException>(() => UpdateManifest.Read(body, signature, key, new Version("0.2.0")));
    }
}
