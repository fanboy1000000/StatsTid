using System.Globalization;
using StatsTid.SharedKernel.Calendar;
using var w = new StreamWriter(args[0]);
var n = 0;
foreach (var (type, quota, start) in new[] {
    ("VACATION", 25m, new DateOnly(2025,9,1)), ("VACATION", 25m, new DateOnly(2023,9,1)),
    ("SPECIAL_HOLIDAY", 5m, new DateOnly(2025,1,1)), ("SPECIAL_HOLIDAY", 5m, new DateOnly(2024,1,1)) })
{
    var edges = new List<DateOnly?> { null };
    for (var i = -2; i < 14; i++)
    {
        var f = start.AddMonths(i); var l = f.AddMonths(1).AddDays(-1);
        edges.AddRange(new DateOnly?[] { f, f.AddDays(1), f.AddDays(14), l.AddDays(-1), l });
    }
    foreach (var hire in edges) foreach (var end in edges)
    {
        var asOfs = new SortedSet<DateOnly>();
        for (var i = -2; i < 16; i++) asOfs.Add(start.AddMonths(i + 1).AddDays(-1));
        asOfs.Add(start.AddYears(1).AddDays(-1));
        if (end is { } e) asOfs.Add(e);
        foreach (var a in asOfs)
        {
            w.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{type}|{start:yyyy-MM-dd}|{hire:yyyy-MM-dd}|{end:yyyy-MM-dd}|{a:yyyy-MM-dd}|{AccrualMath.EarnedToDate(type, quota, start, hire, a, end)}"));
            n++;
        }
    }
}
Console.WriteLine($"rows {n}");
