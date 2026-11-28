$ErrorActionPreference = 'Stop'
$source = Split-Path $PSScriptRoot -Parent
$temp = Join-Path ([IO.Path]::GetTempPath()) ("ScrollStrip-tests-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory $temp | Out-Null
try {
    Copy-Item "$source/Models/AppSettings.cs","$source/Models/PadZones.cs" $temp
    @'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>
'@ | Set-Content "$temp/Check.csproj"
    @'
using ScrollStrip;
using System.Text.Json;

int checks = 0;
void Check(bool condition, string description) {
    if (!condition) throw new Exception(description);
    Console.WriteLine(description);
    checks++;
}
AppSettings Read(string json) {
    var s = JsonSerializer.Deserialize<AppSettings>(json)!;
    s.EnsureZoneMap();
    return s;
}
var old = Read("""{"WholePad":false,"EdgeScrollEnabled":false,"AngleDegrees":42,"InertiaStrength":8}""");
string map = old.ZoneMap!;
Check(PadZones.At(map, .5, .5) == 'P', "Legacy center maps to pointer");
Check(PadZones.At(map, 0, .5) == 'V' && PadZones.At(map, 1, .5) == 'V', "Legacy side strips migrate");
Check(PadZones.At(map, .5, 0) == 'V', "Top cross-axis mapping migrates");
Check(old.AngleDegrees == 42 && old.InertiaStrength == 8, "Angle and inertia preserved");
Check(PadZones.At(Read("""{"WholePad":true}""").ZoneMap, .5, .5) == 'V', "Full pad migrates to painted map");
string blank = new string('P', PadZones.CellCount);
map = PadZones.Fill(blank, 34, 20, 30, 18, 'V');
Check(map.Count(c => c=='V') == 15 && PadZones.At(map, 30.5/40, 18.5/24) == 'V', "Interior reversed rectangle includes endpoints");
map = PadZones.Fill(map, 31, 19, 31, 19, 'P');
Check(map.Count(c => c=='V') == 14, "Single-cell erase");
map = PadZones.Fill(map, 39, 23, 39, 23, 'V');
Check(PadZones.At(map, 1, 1) == 'V', "Last row and column reachable");
old.ZoneMap = "AH" + map.Substring(2);
Check(Read(JsonSerializer.Serialize(old)).ZoneMap == "VV" + map.Substring(2), "Both former sideways modes migrate in place");
old.ZoneMap = map;
Check(Read(JsonSerializer.Serialize(old)).ZoneMap == map, "Layout round trip");
Check(Read("""{"ZoneMap":"damaged"}""").ZoneMap!.Length == PadZones.CellCount, "Invalid stored map repaired");
Check(!PadZones.Valid(new string('?', PadZones.CellCount)), "Unknown cell kind rejected");
Console.WriteLine($"{checks} checks passed");
'@ | Set-Content "$temp/Program.cs"
    dotnet run --project "$temp/Check.csproj" -c Release
    if ($LASTEXITCODE) { throw 'Zone checks failed' }
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
