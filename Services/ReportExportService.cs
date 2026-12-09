using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PcChecker.Models;

namespace PcChecker.Services;

public sealed class ReportExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string BuildJson(ScanReport report) => JsonSerializer.Serialize(report, JsonOptions);

    public async Task<string> SaveAsync(string filePath, string content, CancellationToken token)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(filePath, content, new UTF8Encoding(false), token).ConfigureAwait(false);

        var hash = await ComputeFileHashAsync(filePath, token).ConfigureAwait(false);
        await File.WriteAllTextAsync(filePath + ".sha256", hash + Environment.NewLine, new UTF8Encoding(false), token)
            .ConfigureAwait(false);

        return hash;
    }

    private static async Task<string> ComputeFileHashAsync(string filePath, CancellationToken token)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        using var algorithm = SHA256.Create();
        var hash = await algorithm.ComputeHashAsync(stream, token).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public string BuildHtml(ScanReport report)
    {
        var builder = new StringBuilder();

        AppendHtmlHeader(builder);
        AppendSummary(builder, report);
        AppendFiles(builder, report);
        AppendProcesses(builder, report);
        AppendInjections(builder, report);
        AppendTraces(builder, report);
        AppendUsb(builder, report);
        AppendHistory(builder, report);
        AppendBookmarks(builder, report);

        builder.AppendLine("<p class=\"muted\">Контрольная сумма файла отчёта создаётся рядом с ним (файл .sha256). " +
                           "Данные проверки не передавались в сеть.</p>");
        builder.AppendLine("</body></html>");

        return builder.ToString();
    }

    private static void AppendHtmlHeader(StringBuilder builder)
    {
        builder.AppendLine("<!DOCTYPE html>");
        builder.AppendLine("<html lang=\"ru\"><head><meta charset=\"utf-8\" />");
        builder.AppendLine("<title>MercuryChecker — отчёт о проверке</title>");
        builder.AppendLine("<style>");
        builder.AppendLine("body{margin:0;padding:32px;background:#1e1e2e;color:#e0e0e0;font-family:'Segoe UI',Arial,sans-serif}");
        builder.AppendLine("h1{font-size:24px;margin:0 0 6px;color:#b39ddb}");
        builder.AppendLine("h2{font-size:17px;margin:26px 0 10px;color:#b39ddb}");
        builder.AppendLine(".muted{color:#9e9eb3;font-size:13px}");
        builder.AppendLine(".card{background:#252537;border:1px solid #3a3a52;border-radius:12px;padding:18px 20px;margin-top:16px}");
        builder.AppendLine("table{width:100%;border-collapse:collapse;font-size:13px}");
        builder.AppendLine("th{text-align:left;color:#9e9eb3;font-weight:600;border-bottom:1px solid #3a3a52;padding:8px 6px}");
        builder.AppendLine("td{border-bottom:1px solid #2e2e44;padding:7px 6px;vertical-align:top;word-break:break-all}");
        builder.AppendLine("</style></head><body>");
        builder.AppendLine("<h1>MercuryChecker — отчёт о проверке</h1>");
        builder.AppendLine("<p class=\"muted\">Проверка выполнена добровольно, с согласия владельца компьютера.</p>");
    }

    private static void AppendSummary(StringBuilder builder, ScanReport report)
    {
        var critical = report.Files.Count(finding => finding.Severity == FindingSeverity.Critical);

        builder.AppendLine("<div class=\"card\">");
        builder.AppendLine($"<p><strong>Дата и время проверки:</strong> {report.GeneratedAt:dd.MM.yyyy HH:mm:ss}</p>");
        builder.AppendLine($"<p><strong>Компьютер:</strong> {Encode(report.MachineName)} · <strong>пользователь:</strong> {Encode(report.UserName)}</p>");
        builder.AppendLine($"<p><strong>Версия программы:</strong> {Encode(report.ApplicationVersion)} · автор technology0846 (Discord)</p>");
        builder.AppendLine($"<p><strong>Подозрительных файлов:</strong> {report.Files.Count} (критичных: {critical})</p>");
        builder.AppendLine($"<p><strong>Подозрительных процессов:</strong> {report.Processes.Count}</p>");
        builder.AppendLine($"<p><strong>Подозрительных модулей в игре:</strong> {report.Injections.Count}</p>");
        builder.AppendLine($"<p><strong>Удалённых файлов и запусков, требующих внимания:</strong> {report.Traces.Count}</p>");
        builder.AppendLine($"<p><strong>USB-накопителей в истории:</strong> {report.UsbDevices.Count}</p>");
        builder.AppendLine($"<p><strong>Совпадений в истории браузеров:</strong> {report.HistoryMatches.Count}</p>");
        builder.AppendLine($"<p><strong>Совпадений в закладках:</strong> {report.BookmarkMatches.Count}</p>");
        builder.AppendLine("</div>");

        builder.AppendLine("<h2>Проверенные папки</h2>");
        builder.AppendLine("<div class=\"card\"><ul>");

        foreach (var root in report.ScannedRoots)
        {
            builder.AppendLine($"<li>{Encode(root)}</li>");
        }

        builder.AppendLine("</ul></div>");
    }

    private static void AppendFiles(StringBuilder builder, ScanReport report)
    {
        builder.AppendLine("<h2>Файлы</h2>");

        if (report.Files.Count == 0)
        {
            builder.AppendLine("<p class=\"muted\">Подозрительных файлов не найдено.</p>");
            return;
        }

        builder.AppendLine("<table><thead><tr><th>Файл</th><th>Категория</th><th>Важность</th><th>Риск</th><th>Причина</th><th>Путь</th><th>Размер</th></tr></thead><tbody>");

        foreach (var finding in report.Files)
        {
            builder.AppendLine("<tr>");
            builder.AppendLine($"<td>{Encode(finding.FileName)}</td>");
            builder.AppendLine($"<td>{Encode(finding.Category)}</td>");
            builder.AppendLine($"<td>{Encode(finding.SeverityText)}</td>");
            builder.AppendLine($"<td>{finding.RiskScore}%</td>");
            builder.AppendLine($"<td>{Encode(finding.Reason)}</td>");
            builder.AppendLine($"<td>{Encode(finding.FullPath)}</td>");
            builder.AppendLine($"<td>{Encode(finding.SizeText)}</td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
    }

    private static void AppendProcesses(StringBuilder builder, ScanReport report)
    {
        builder.AppendLine("<h2>Процессы</h2>");

        if (report.Processes.Count == 0)
        {
            builder.AppendLine("<p class=\"muted\">Подозрительных процессов не найдено.</p>");
            return;
        }

        builder.AppendLine("<table><thead><tr><th>Процесс</th><th>PID</th><th>Путь</th><th>Издатель</th><th>Причина</th></tr></thead><tbody>");

        foreach (var finding in report.Processes)
        {
            builder.AppendLine("<tr>");
            builder.AppendLine($"<td>{Encode(finding.Name)}</td>");
            builder.AppendLine($"<td>{finding.ProcessId}</td>");
            builder.AppendLine($"<td>{Encode(finding.PathText)}</td>");
            builder.AppendLine($"<td>{Encode(finding.CompanyText)}</td>");
            builder.AppendLine($"<td>{Encode(finding.Reason)}</td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
    }

    private static void AppendHistory(StringBuilder builder, ScanReport report)
    {
        builder.AppendLine("<h2>Совпадения в истории браузеров</h2>");

        if (report.HistoryMatches.Count == 0)
        {
            builder.AppendLine("<p class=\"muted\">Совпадений по ключевым словам не найдено.</p>");
            return;
        }

        builder.AppendLine("<table><thead><tr><th>Браузер</th><th>Заголовок</th><th>Адрес</th><th>Посещение</th><th>Слово</th></tr></thead><tbody>");

        foreach (var visit in report.HistoryMatches)
        {
            builder.AppendLine("<tr>");
            builder.AppendLine($"<td>{Encode(visit.Browser)} / {Encode(visit.Profile)}</td>");
            builder.AppendLine($"<td>{Encode(visit.TitleText)}</td>");
            builder.AppendLine($"<td>{Encode(visit.Url)}</td>");
            builder.AppendLine($"<td>{Encode(visit.VisitedText)}</td>");
            builder.AppendLine($"<td>{Encode(visit.KeywordText)}</td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
    }

    private static void AppendBookmarks(StringBuilder builder, ScanReport report)
    {
        builder.AppendLine("<h2>Совпадения в закладках</h2>");

        if (report.BookmarkMatches.Count == 0)
        {
            builder.AppendLine("<p class=\"muted\">Совпадений по ключевым словам не найдено.</p>");
            return;
        }

        builder.AppendLine("<table><thead><tr><th>Браузер</th><th>Название</th><th>Адрес</th><th>Папка</th><th>Слово</th></tr></thead><tbody>");

        foreach (var bookmark in report.BookmarkMatches)
        {
            builder.AppendLine("<tr>");
            builder.AppendLine($"<td>{Encode(bookmark.Browser)} / {Encode(bookmark.Profile)}</td>");
            builder.AppendLine($"<td>{Encode(bookmark.TitleText)}</td>");
            builder.AppendLine($"<td>{Encode(bookmark.Url)}</td>");
            builder.AppendLine($"<td>{Encode(bookmark.FolderText)}</td>");
            builder.AppendLine($"<td>{Encode(bookmark.KeywordText)}</td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
    }

    private static void AppendInjections(StringBuilder builder, ScanReport report)
    {
        builder.AppendLine("<h2>Модули, загруженные в процесс игры</h2>");

        if (report.Injections.Count == 0)
        {
            builder.AppendLine("<p class=\"muted\">Подозрительных модулей в процессе игры не найдено.</p>");
            return;
        }

        builder.AppendLine("<table><thead><tr><th>Модуль</th><th>Процесс</th><th>Подпись</th><th>Издатель</th><th>Причина</th><th>Путь</th></tr></thead><tbody>");

        foreach (var item in report.Injections)
        {
            builder.AppendLine("<tr>");
            builder.AppendLine($"<td>{Encode(item.ModuleName)}</td>");
            builder.AppendLine($"<td>{Encode(item.ProcessName)}</td>");
            builder.AppendLine($"<td>{Encode(item.SignatureText)}</td>");
            builder.AppendLine($"<td>{Encode(item.CompanyText)}</td>");
            builder.AppendLine($"<td>{Encode(item.ReasonText)}</td>");
            builder.AppendLine($"<td>{Encode(item.ModulePath)}</td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
    }

    private static void AppendTraces(StringBuilder builder, ScanReport report)
    {
        builder.AppendLine("<h2>Удалённые файлы и журнал запусков</h2>");

        if (report.Traces.Count == 0)
        {
            builder.AppendLine("<p class=\"muted\">Требующих внимания записей не найдено.</p>");
            return;
        }

        builder.AppendLine("<table><thead><tr><th>Тип</th><th>Объект</th><th>Когда</th><th>Метка</th><th>Путь</th></tr></thead><tbody>");

        foreach (var item in report.Traces)
        {
            builder.AppendLine("<tr>");
            builder.AppendLine($"<td>{Encode(item.Kind)}</td>");
            builder.AppendLine($"<td>{Encode(item.Target)}</td>");
            builder.AppendLine($"<td>{Encode(item.TimestampText)}</td>");
            builder.AppendLine($"<td>{Encode(item.MarkerText)}</td>");
            builder.AppendLine($"<td>{Encode(item.PathText)}</td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
    }

    private static void AppendUsb(StringBuilder builder, ScanReport report)
    {
        builder.AppendLine("<h2>USB-накопители в истории</h2>");

        if (report.UsbDevices.Count == 0)
        {
            builder.AppendLine("<p class=\"muted\">История USB-накопителей пуста или недоступна.</p>");
            return;
        }

        builder.AppendLine("<table><thead><tr><th>Устройство</th><th>Серийный номер</th><th>Подключено</th><th>Извлечено</th></tr></thead><tbody>");

        foreach (var item in report.UsbDevices)
        {
            builder.AppendLine("<tr>");
            builder.AppendLine($"<td>{Encode(item.Name)}</td>");
            builder.AppendLine($"<td>{Encode(item.SerialText)}</td>");
            builder.AppendLine($"<td>{Encode(item.ConnectedText)}</td>");
            builder.AppendLine($"<td>{Encode(item.RemovedText)}</td>");
            builder.AppendLine("</tr>");
        }

        builder.AppendLine("</tbody></table>");
    }

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
