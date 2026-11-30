using MTU.Core.Data;

// One-off data tools, run from the repository root:
//
//   dotnet run --project MTU.DataTools -- convert-legacy [--legacy <mtu.dat>] [--data <folder>] [--user <folder>]
//
// convert-legacy splits the old single-file mtu.dat into data/charted-space.dat,
// data/core-data.dat and one file per campaign in the user's mtu folder. The old file is read from
// a copy and left as it was.

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

if (args.Length == 0 || args[0] != "convert-legacy")
{
    Console.Error.WriteLine(
        "Usage: convert-legacy [--legacy <mtu.dat>] [--data <folder>] [--user <folder>]"
    );
    return 2;
}

var locations = DataLocations.Default(
    Directory.GetCurrentDirectory(),
    Option("--data"),
    Option("--user")
);
var legacy =
    Option("--legacy") ?? Path.Combine(locations.UserDirectory, LegacyConverter.LegacyFileName);
Console.WriteLine($"Old file:        {legacy}");
Console.WriteLine($"Data directory:  {locations.DataDirectory}");
Console.WriteLine($"User directory:  {locations.UserDirectory}");
Console.WriteLine();

LegacyConversionReport report;
try
{
    report = LegacyConverter.Convert(legacy, locations);
}
catch (Exception ex) when (ex is InvalidOperationException or IOException)
{
    Console.Error.WriteLine($"Nothing was converted: {ex.Message}");
    return 1;
}

Console.WriteLine("Files written:");
foreach (var file in report.Files)
    Console.WriteLine($"  {new FileInfo(file).Length, 12:N0} bytes  {file}");
Console.WriteLine();
Console.WriteLine($"{"Table", -26}{"Old", 10}{"New", 10}");
foreach (var count in report.Counts)
    Console.WriteLine(
        $"{count.Table, -26}{count.Legacy, 10:N0}{count.Converted, 10:N0}  {(count.Matches ? "" : "MISMATCH ")}{count.Note}"
    );
Console.WriteLine();
Console.WriteLine($"Current campaign: {report.CurrentCampaign ?? "(none)"}");
Console.WriteLine(
    report.Matches
        ? "Every row is accounted for."
        : "Some counts differ. Check the lines marked MISMATCH before using the new files."
);
return report.Matches ? 0 : 1;
