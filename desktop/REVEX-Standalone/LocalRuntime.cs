using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace LIBER.REVEX.Standalone;

internal sealed class LocalRuntime : IAsyncDisposable
{
    private const string ListenUrl = "http://127.0.0.1:47821";
    private readonly string _wwwRoot;
    private readonly string _dataRoot;
    private readonly string _rootConfig;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private WebApplication? _app;
    private readonly FileExtensionContentTypeProvider _mime = new();

    public string ProjectRoot { get; private set; }

    public LocalRuntime(string wwwRoot, string dataRoot)
    {
        _wwwRoot = Path.GetFullPath(wwwRoot);
        _dataRoot = Path.GetFullPath(dataRoot);
        Directory.CreateDirectory(_dataRoot);
        _rootConfig = Path.Combine(_dataRoot, "project-root.json");
        ProjectRoot = LoadProjectRoot();
    }

    public string SetProjectRoot(string path)
    {
        string expanded = Environment.ExpandEnvironmentVariables((path ?? "").Trim().Trim('"'));
        if (string.IsNullOrWhiteSpace(expanded) || !Directory.Exists(expanded))
            throw new DirectoryNotFoundException("Choose an existing project storage folder.");
        string full = Path.GetFullPath(expanded);
        ProjectRoot = full;
        Directory.CreateDirectory(Path.Combine(ProjectRoot, "REVEX", "Projects"));
        string temp = _rootConfig + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new { path = ProjectRoot }, JsonOptions));
        File.Move(temp, _rootConfig, true);
        return ProjectRoot;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_app is not null) return;
        if (!Directory.Exists(_wwwRoot))
            throw new DirectoryNotFoundException("REVEX wwwroot is missing: " + _wwwRoot);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _wwwRoot,
            Args = Array.Empty<string>()
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = null);
        builder.WebHost.UseUrls(ListenUrl);

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "same-origin";
            await next();
        });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(_wwwRoot),
            ContentTypeProvider = _mime,
            ServeUnknownFileTypes = true,
            DefaultContentType = "application/octet-stream"
        });

        app.MapGet("/", () => Results.Redirect("/liber-apps/apps/revex/index.local.html"));
        app.MapGet("/api/local/health", () => Results.Json(new
        {
            ok = true,
            product = "REVEX Desktop",
            channel = "standalone-local",
            projectRoot = ProjectRoot,
            localAiEndpoint = "http://127.0.0.1:11434",
            aiProcessing = "local-only",
            cloudRuntime = false
        }, JsonOptions));

        app.MapGet("/api/local/project/root", () => Results.Json(new
        {
            path = ProjectRoot,
            name = Path.GetFileName(ProjectRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        }, JsonOptions));

        app.MapGet("/api/local/ollama/tags", async (HttpContext context) =>
        {
            try
            {
                using var response = await _http.GetAsync("http://127.0.0.1:11434/api/tags", context.RequestAborted);
                context.Response.StatusCode = (int)response.StatusCode;
                context.Response.ContentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
                await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
            }
            catch (Exception ex)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsJsonAsync(new { error = "Ollama is not reachable on 127.0.0.1:11434.", detail = ex.Message }, JsonOptions, context.RequestAborted);
            }
        });

        app.MapPost("/api/local/ollama/chat", async (HttpContext context) =>
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:11434/api/chat");
                request.Content = new StreamContent(context.Request.Body);
                request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(context.Request.ContentType ?? "application/json");
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
                context.Response.StatusCode = (int)response.StatusCode;
                context.Response.ContentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
                await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
            }
            catch (Exception ex)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsJsonAsync(new { error = "Local WALLT inference failed. Confirm Ollama is running.", detail = ex.Message }, JsonOptions, context.RequestAborted);
            }
        });

        app.MapPost("/api/local/project/root", async (HttpContext context) =>
        {
            using var doc = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            string path = doc.RootElement.TryGetProperty("path", out var value) ? value.GetString() ?? "" : "";
            try
            {
                return Results.Json(new { ok = true, path = SetProjectRoot(path) }, JsonOptions);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        app.MapGet("/api/local/projects", () => Results.Json(ListLocalProjects(), JsonOptions));

        app.MapPost("/api/local/projects/{projectId}/revisions/{revision}/{fileName}", async (
            HttpContext context, string projectId, string revision, string fileName) =>
        {
            string target;
            try { target = PackageFilePath(projectId, revision, fileName); }
            catch (Exception ex) { return Results.BadRequest(new { error = ex.Message }); }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, useAsync: true))
                await context.Request.Body.CopyToAsync(output, context.RequestAborted);
            return Results.Json(new { ok = true, name = Path.GetFileName(target), bytes = new FileInfo(target).Length }, JsonOptions);
        });

        app.MapPost("/api/local/projects/{projectId}/revisions/{revision}/commit", async (
            HttpContext context, string projectId, string revision) =>
        {
            try
            {
                var projectDir = ProjectDirectory(projectId);
                var revisionDir = PackageRevisionDirectory(projectId, revision);
                if (!Directory.Exists(revisionDir)) return Results.BadRequest(new { error = "No revision files were uploaded." });
                using var input = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
                var metadata = JsonSerializer.SerializeToElement(input.RootElement, JsonOptions);
                var pointer = new
                {
                    schema = "liber.revex.local-revision.v1",
                    projectId,
                    revision,
                    committedAt = DateTimeOffset.UtcNow,
                    metadata
                };
                Directory.CreateDirectory(projectDir);
                AtomicWrite(Path.Combine(projectDir, "current.json"), JsonSerializer.Serialize(pointer, JsonOptions));
                return Results.Json(new { ok = true, projectId, revision }, JsonOptions);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        app.MapGet("/api/local/projects/{projectId}/current", (string projectId) =>
        {
            try
            {
                string projectDir = ProjectDirectory(projectId);
                string currentPath = Path.Combine(projectDir, "current.json");
                if (!File.Exists(currentPath)) return Results.NotFound(new { error = "This local project has no imported Revit revision yet." });
                using var pointer = JsonDocument.Parse(File.ReadAllText(currentPath));
                string revision = pointer.RootElement.GetProperty("revision").GetString() ?? "";
                string revisionDir = PackageRevisionDirectory(projectId, revision);
                JsonElement metadata = pointer.RootElement.GetProperty("metadata");
                string? modelFile = FindModelFile(revisionDir);
                string? fallbackFile = FindFallbackModelFile(revisionDir);
                object? ReadJson(string fileName) => ReadJsonObject(Path.Combine(revisionDir, fileName));
                return Results.Json(new
                {
                    projectId,
                    revision,
                    syncedAt = pointer.RootElement.GetProperty("committedAt").GetDateTimeOffset(),
                    project = ReadJson("project.json"),
                    design = ReadJson("design-book.json"),
                    viewer = ReadJson("viewer-model.json"),
                    specPush = ReadJson("spec-revit-push.json"),
                    integrity = ReadJson("integrity.json"),
                    modelFormat = modelFile?.EndsWith(".rvxmesh.gz", StringComparison.OrdinalIgnoreCase) == true ? "rvxmesh-gzip" :
                                  modelFile?.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) == true ? "fbx" : null,
                    modelUrl = modelFile is null ? null : $"/api/local/projects/{Uri.EscapeDataString(projectId)}/revisions/{Uri.EscapeDataString(revision)}/{Uri.EscapeDataString(modelFile)}",
                    fallbackModelUrl = fallbackFile is null ? null : $"/api/local/projects/{Uri.EscapeDataString(projectId)}/revisions/{Uri.EscapeDataString(revision)}/{Uri.EscapeDataString(fallbackFile)}",
                    cloud = false,
                    localOnly = true
                }, JsonOptions);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapGet("/api/local/projects/{projectId}/revisions/{revision}/{fileName}", (string projectId, string revision, string fileName) =>
        {
            try
            {
                string path = PackageFilePath(projectId, revision, fileName);
                if (!File.Exists(path)) return Results.NotFound();
                string contentType = _mime.TryGetContentType(path, out var found) ? found : "application/octet-stream";
                return Results.File(path, contentType, enableRangeProcessing: true);
            }
            catch (Exception ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        app.MapGet("/api/local/docs/{projectId}", (string projectId) =>
        {
            try
            {
                string docsDir = DocsDirectory(projectId);
                Directory.CreateDirectory(docsDir);
                var rows = Directory.EnumerateFiles(docsDir, "*", SearchOption.AllDirectories)
                    .Select(path =>
                    {
                        string relative = Path.GetRelativePath(docsDir, path).Replace('\\', '/');
                        string[] parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
                        string fileName = parts.LastOrDefault() ?? Path.GetFileName(path);
                        string folderPath = parts.Length > 1 ? string.Join('/', parts[..^1]) : "record_in/docs";
                        return new
                        {
                            id = "local_" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(relative))).ToLowerInvariant()[..16],
                            type = "file", name = fileName, folderPath, size = new FileInfo(path).Length,
                            mimeType = _mime.TryGetContentType(path, out var type) ? type : "application/octet-stream",
                            source = "manual", editable = true, local = true,
                            localUrl = $"/api/local/docs/{Uri.EscapeDataString(projectId)}/{string.Join('/', parts.Select(Uri.EscapeDataString))}"
                        };
                    }).OrderBy(row => row.folderPath).ThenBy(row => row.name).ToArray();
                return Results.Json(rows, JsonOptions);
            }
            catch (Exception ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        app.MapPost("/api/local/docs/{projectId}/{**relativePath}", async (
            HttpContext context, string projectId, string relativePath) =>
        {
            try
            {
                string docsDir = DocsDirectory(projectId);
                string target = SafeChildPath(docsDir, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 256 * 1024, useAsync: true);
                await context.Request.Body.CopyToAsync(output, context.RequestAborted);
                return Results.Json(new { ok = true, name = Path.GetFileName(target), size = new FileInfo(target).Length }, JsonOptions);
            }
            catch (Exception ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        app.MapGet("/api/local/docs/{projectId}/{**relativePath}", (string projectId, string relativePath) =>
        {
            try
            {
                string target = SafeChildPath(DocsDirectory(projectId), relativePath);
                if (!File.Exists(target)) return Results.NotFound();
                string type = _mime.TryGetContentType(target, out var found) ? found : "application/octet-stream";
                return Results.File(target, type, enableRangeProcessing: true);
            }
            catch (Exception ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        app.MapGet("/api/local/lan/info", () => Results.Json(new
        {
            host = Environment.MachineName,
            port = 47821,
            transport = "local-loopback",
            lanEnabled = false,
            addresses = GetLanAddresses(),
            note = "LAN sharing is not exposed by this workstation host yet."
        }, JsonOptions));

        app.MapFallback(() => Results.NotFound("REVEX local resource not found."));
        _app = app;
        await app.StartAsync(cancellationToken);
        ProjectRoot = Directory.Exists(ProjectRoot) ? ProjectRoot : SetProjectRoot(DefaultProjectRoot());
    }

    private string LoadProjectRoot()
    {
        try
        {
            if (File.Exists(_rootConfig))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_rootConfig));
                string? path = doc.RootElement.TryGetProperty("path", out var value) ? value.GetString() : null;
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) return Path.GetFullPath(path);
            }
        }
        catch { }
        string fallback = DefaultProjectRoot();
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    private static string DefaultProjectRoot()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "REVEX Projects");
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private string ProjectDirectory(string projectId)
    {
        string safeId = SafeSegment(projectId);
        return Path.Combine(ProjectRoot, "REVEX", "Projects", safeId);
    }

    private string PackageRevisionDirectory(string projectId, string revision)
    {
        return Path.Combine(ProjectDirectory(projectId), "Revisions", SafeSegment(revision));
    }

    private string PackageFilePath(string projectId, string revision, string fileName)
    {
        return Path.Combine(PackageRevisionDirectory(projectId, revision), SafeSegment(fileName));
    }

    private string DocsDirectory(string projectId)
    {
        return Path.Combine(ProjectDirectory(projectId), "Documents");
    }

    private static string SafeSegment(string value)
    {
        string cleaned = (value ?? "").Trim();
        if (cleaned.Length == 0 || cleaned is "." or ".." || cleaned.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            cleaned.Contains('/') || cleaned.Contains('\\'))
            throw new ArgumentException("Invalid project, revision or file name.");
        return cleaned;
    }

    private static string SafeChildPath(string baseDirectory, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) throw new ArgumentException("A relative file path is required.");
        string normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        string fullBase = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string fullPath = Path.GetFullPath(Path.Combine(fullBase, normalized));
        if (!fullPath.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("The requested file path escapes the project storage folder.");
        return fullPath;
    }

    private IReadOnlyList<object> ListLocalProjects()
    {
        string root = Path.Combine(ProjectRoot, "REVEX", "Projects");
        if (!Directory.Exists(root)) return Array.Empty<object>();
        var rows = new List<object>();
        foreach (string dir in Directory.EnumerateDirectories(root))
        {
            try
            {
                string pointer = Path.Combine(dir, "current.json");
                if (!File.Exists(pointer)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(pointer));
                string projectId = doc.RootElement.GetProperty("projectId").GetString() ?? Path.GetFileName(dir);
                string revision = doc.RootElement.GetProperty("revision").GetString() ?? "";
                string revisionDir = PackageRevisionDirectory(projectId, revision);
                using var projectJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(revisionDir, "project.json")));
                string name = projectJson.RootElement.TryGetProperty("name", out var value) ? value.GetString() ?? projectId : projectId;
                string code = projectJson.RootElement.TryGetProperty("code", out var codeValue) ? codeValue.GetString() ?? "" : "";
                rows.Add(new { id = projectId, name, code, ownerId = "local", memberIds = new[] { "local" }, status = "Active", revexProject = true, local = true, revision });
            }
            catch { }
        }
        return rows;
    }

    private static object? ReadJsonObject(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.Clone();
        }
        catch { return null; }
    }

    private static string? FindModelFile(string revisionDir)
    {
        if (!Directory.Exists(revisionDir)) return null;
        return Directory.EnumerateFiles(revisionDir)
            .Select(Path.GetFileName)
            .FirstOrDefault(name => name is not null && (name.EndsWith(".rvxmesh.gz", StringComparison.OrdinalIgnoreCase) ||
                                                        name.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)));
    }

    private static string? FindFallbackModelFile(string revisionDir)
    {
        if (!Directory.Exists(revisionDir)) return null;
        return Directory.EnumerateFiles(revisionDir)
            .Select(Path.GetFileName)
            .FirstOrDefault(name => name is not null && name.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
    }

    private static void AtomicWrite(string target, string content)
    {
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, target, true);
    }

    private static string[] GetLanAddresses()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(item => item.OperationalStatus == OperationalStatus.Up &&
                           item.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                           item.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
            .SelectMany(item => item.GetIPProperties().UnicastAddresses)
            .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork &&
                              !IPAddress.IsLoopback(address.Address))
            .Select(address => address.Address.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await _app.StopAsync(timeout.Token);
            await _app.DisposeAsync();
            _app = null;
        }
        _http.Dispose();
    }
}
