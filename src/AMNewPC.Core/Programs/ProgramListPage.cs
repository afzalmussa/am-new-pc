using System.Globalization;
using System.Net;
using System.Text;

namespace AMNewPC.Core.Programs;

/// <summary>
/// A plain web page listing the old PC's programs, saved with the backup. It opens in any browser
/// on any PC and prints cleanly. It has no scripts and loads nothing from the internet.
/// </summary>
public static class ProgramListPage
{
    public const string FileName = "Programs on the old PC.html";

    public static string Build(IReadOnlyList<InstalledProgram> programs, string pcName, DateTimeOffset when)
    {
        var date = when.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("en-GB"));
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>"); // wording-check: ignore
        html.AppendLine("<html lang=\"en-GB\">");
        html.AppendLine("<head>");
        html.AppendLine("<meta charset=\"utf-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        html.Append("<title>Programs on ").Append(E(pcName)).AppendLine("</title>");
        html.AppendLine("""
            <style>
              body { font-family: "Segoe UI", Arial, sans-serif; color: #23243A; margin: 2rem auto; max-width: 52rem; padding: 0 1rem; line-height: 1.5; }
              h1 { font-size: 1.7rem; margin-bottom: 0.25rem; }
              h2 { font-size: 1.25rem; margin-top: 2rem; }
              p.intro { color: #4A4C66; }
              table { border-collapse: collapse; width: 100%; }
              th, td { text-align: left; padding: 0.4rem 0.6rem; border-bottom: 1px solid #C5C8DA; vertical-align: top; }
              th { background: #E3E5F1; }
              td.tick { width: 2.5rem; }
              .box { display: inline-block; width: 1rem; height: 1rem; border: 2px solid #23243A; border-radius: 3px; }
              .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
              footer { margin-top: 2.5rem; color: #4A4C66; font-size: 0.9rem; }
              @media print { body { margin: 0; max-width: none; } h2 { break-after: avoid; } tr { break-inside: avoid; } }
            </style>
            """);
        html.AppendLine("</head>");
        html.AppendLine("<body>");
        html.Append("<h1>Programs on ").Append(E(pcName)).AppendLine("</h1>");
        html.Append("<p class=\"intro\">AM New PC made this list on ").Append(E(date))
            .AppendLine(". Programs can't be copied to a new PC like files can, so keep this list to remember what to install again. Tick each one off as you go. You only need the ones you still use.</p>");

        Section(html, "Your programs", null, programs.Where(p => p.Kind == ProgramKind.App).ToList(), withTicks: true);
        Section(html, "Drivers for this PC's parts",
            "These are for the old PC's own parts, such as its graphics, sound or touchpad. Your new PC needs its own, which usually come with it or arrive through Windows Update. Don't install these on the new PC.",
            programs.Where(p => p.Kind == ProgramKind.Driver).ToList(), withTicks: false);
        Section(html, "Behind-the-scenes parts",
            "Other programs use these to run. They come back by themselves when you install the programs that need them, so you don't need to do anything with these.",
            programs.Where(p => p.Kind == ProgramKind.BehindTheScenes).ToList(), withTicks: false);

        html.AppendLine("<footer>Made by AM New PC from AM Software, amsoftware.uk</footer>");
        html.AppendLine("</body>");
        html.AppendLine("</html>");
        return html.ToString();
    }

    private static void Section(StringBuilder html, string heading, string? note, IReadOnlyList<InstalledProgram> programs, bool withTicks)
    {
        if (programs.Count == 0)
        {
            return;
        }

        html.Append("<h2>").Append(E(heading)).Append(" (").Append(programs.Count.ToString(CultureInfo.InvariantCulture)).AppendLine(")</h2>");
        if (note is not null)
        {
            html.Append("<p>").Append(E(note)).AppendLine("</p>");
        }

        html.AppendLine("<table>");
        html.Append("<thead><tr>");
        if (withTicks)
        {
            html.Append("<th><span class=\"visually-hidden\">Done</span></th>");
        }

        html.AppendLine("<th>Program</th><th>Made by</th><th>Version</th></tr></thead>");
        html.AppendLine("<tbody>");
        foreach (var program in programs)
        {
            html.Append("<tr>");
            if (withTicks)
            {
                html.Append("<td class=\"tick\"><span class=\"box\"></span></td>");
            }

            html.Append("<td>").Append(E(program.Name)).Append("</td>");
            html.Append("<td>").Append(E(program.Publisher ?? "")).Append("</td>");
            html.Append("<td>").Append(E(program.Version ?? "")).AppendLine("</td></tr>");
        }

        html.AppendLine("</tbody>");
        html.AppendLine("</table>");
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
