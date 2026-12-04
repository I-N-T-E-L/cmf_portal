using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Hosting;
using System.Web.SessionState;

public sealed class CmfPptxDownloadHandler : IHttpHandler, IRequiresSessionState
{
    private const string SessionPrefix = "CmfPulsePptxDownload:";
    private static readonly TimeSpan ReportLifetime = TimeSpan.FromHours(24);

    [Serializable]
    private sealed class ReportDownload
    {
        public string FileName;
        public string DownloadFileName;
    }

    public bool IsReusable { get { return false; } }

    public static string ResolveReportsDirectory()
    {
        string mapped = HostingEnvironment.MapPath("~/App_Data/ask-cmf-pulse/generated-reports");
        if (!string.IsNullOrWhiteSpace(mapped)) return mapped;
        string root = AppDomain.CurrentDomain.BaseDirectory;
        if (Directory.Exists(Path.Combine(root, "cmf_portal"))) root = Path.Combine(root, "cmf_portal");
        return Path.Combine(root, "App_Data", "ask-cmf-pulse", "generated-reports");
    }

    public static string RegisterDownload(HttpContext context, string fullPath)
    {
        return RegisterDownload(context, fullPath, ResolveReportsDirectory());
    }

    internal static string RegisterDownload(HttpContext context, string fullPath, string directory, string downloadFileName = null)
    {
        if (context == null || context.Session == null) throw new InvalidOperationException("A portal session is required for PowerPoint downloads.");
        string fileName = Path.GetFileName(fullPath);
        if (!IsReportName(fileName) || !string.Equals(Path.GetDirectoryName(Path.GetFullPath(fullPath)), Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The report must be in the private PowerPoint output folder.", "fullPath");
        if (downloadFileName != null && !IsDownloadName(downloadFileName))
            throw new ArgumentException("The PowerPoint download filename is invalid.", "downloadFileName");
        DeleteExpiredReports(directory);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("The generated PowerPoint is unavailable.");
        string token = Guid.NewGuid().ToString("N");
        context.Session[SessionPrefix + token] = new ReportDownload { FileName = fileName, DownloadFileName = downloadFileName ?? fileName };
        return "CmfPptxDownload.ashx?token=" + token;
    }

    public void ProcessRequest(HttpContext context)
    {
        ProcessDownload(context, ResolveReportsDirectory());
    }

    internal static void ProcessDownload(HttpContext context, string directory)
    {
        HttpResponse response = context.Response;
        response.Cache.SetCacheability(HttpCacheability.NoCache);
        response.Cache.SetNoStore();
        response.AddHeader("X-Content-Type-Options", "nosniff");
        if (context.Request.HttpMethod != "GET" && context.Request.HttpMethod != "HEAD")
        {
            response.StatusCode = 405;
            response.AddHeader("Allow", "GET, HEAD");
            return;
        }

        DeleteExpiredReports(directory);
        string token = context.Request.QueryString["token"] ?? string.Empty;
        Guid parsedToken;
        object entry = Guid.TryParseExact(token, "N", out parsedToken) && context.Session != null
            ? context.Session[SessionPrefix + token] : null;
        ReportDownload download = entry as ReportDownload;
        string fileName = download != null ? download.FileName : entry as string;
        string downloadFileName = download != null ? download.DownloadFileName : fileName;
        string path = IsReportName(fileName) && IsDownloadName(downloadFileName) ? Path.Combine(directory, fileName) : null;
        if (path == null || !File.Exists(path))
        {
            if (context.Session != null && Guid.TryParseExact(token, "N", out parsedToken)) context.Session.Remove(SessionPrefix + token);
            response.StatusCode = 410;
            response.TrySkipIisCustomErrors = true;
            response.ContentType = "text/plain";
            response.Write("This download has expired or was already downloaded. Generate the report again.");
            return;
        }

        response.ContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation";
        response.AddHeader("Content-Disposition", "attachment; filename=\"" + downloadFileName + "\"");
        response.AddHeader("Content-Length", new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture));
        response.AddHeader("Accept-Ranges", "none");
        if (context.Request.HttpMethod == "HEAD")
        {
            response.SuppressContent = true;
            return;
        }

        response.BufferOutput = false;
        try
        {
            if (TransferAndDelete(path, response.OutputStream, response.Flush, () => response.IsClientConnected))
                context.Session.Remove(SessionPrefix + token);
        }
        catch (IOException)
        {
            System.Diagnostics.Trace.TraceWarning("CMF Pulse PowerPoint transfer or cleanup failed; the report remains available for retry or expiry cleanup.");
        }
        catch (HttpException)
        {
            System.Diagnostics.Trace.TraceWarning("CMF Pulse PowerPoint transfer was interrupted; the report remains available for retry.");
        }
    }

    internal static bool TransferAndDelete(string path, Stream output, Action flush, Func<bool> isClientConnected)
    {
        using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            input.CopyTo(output, 65536);
            flush();
            if (!isClientConnected()) return false;
        }
        File.Delete(path);
        return true;
    }

    internal static void DeleteExpiredReports(string directory)
    {
        if (!Directory.Exists(directory)) return;
        DateTime cutoff = DateTime.UtcNow.Subtract(ReportLifetime);
        foreach (string path in Directory.GetFiles(directory, "CMF_Pulse_*.pptx"))
        {
            if (!IsReportName(Path.GetFileName(path))) continue;
            try
            {
                if (File.GetLastWriteTimeUtc(path) < cutoff) File.Delete(path);
            }
            catch (IOException) { System.Diagnostics.Trace.TraceWarning("An expired CMF Pulse PowerPoint is in use; cleanup will retry on a later request."); }
        }
    }

    private static bool IsReportName(string fileName)
    {
        return !string.IsNullOrEmpty(fileName) && Regex.IsMatch(fileName, @"\ACMF_Pulse_[A-Za-z0-9_-]+\.pptx\z", RegexOptions.CultureInvariant);
    }

    private static bool IsDownloadName(string fileName)
    {
        return IsReportName(fileName) || (!string.IsNullOrEmpty(fileName)
            && Regex.IsMatch(fileName, @"\A(?:[A-Za-z0-9_-]+_)?CMFs_WW[0-9]{2}\.[1-7]\.pptx\z", RegexOptions.CultureInvariant));
    }
}