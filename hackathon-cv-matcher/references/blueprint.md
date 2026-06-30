# Blueprint — Complete File Contents

Replace `{AppName}` with actual project name (e.g. `CvRanker`).

> **Storage-specific files** (AppHost, CvStoreService, EmbeddingService, DB context) are in [./storage-options.md](./storage-options.md).  
> This file contains files that are **the same across all storage options**.

---

## 1. {AppName}.Api.csproj

> Base packages only. For Qdrant add `Aspire.Qdrant.Client 13.1.2`. For PostgreSQL see storage-options.md §C3.

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="itext7" Version="9.*" />
    <PackageReference Include="itext7.bouncy-castle-adapter" Version="9.*" />
    <PackageReference Include="Microsoft.AspNetCore.OpenApi" Version="10.0.3" />
    <PackageReference Include="Scalar.AspNetCore" Version="2.13.22" />
  </ItemGroup>
</Project>
```

---

## 2. {AppName}.Client.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk.BlazorWebAssembly">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.Components.WebAssembly" Version="10.0.3" />
    <PackageReference Include="Microsoft.AspNetCore.Components.WebAssembly.DevServer" Version="10.0.3" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

---

## 3. {AppName}.Api/appsettings.json

```json
{
  "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } },
  "AllowedHosts": "*",

  "AI": {
    "Provider": "Ollama",
    "Ollama": {
      "BaseUrl": "http://localhost:11434",
      "ChatModel": "qwen2.5:1.5b",
      "TimeoutMinutes": 5
    },
    "OpenAI": {
      "ApiKey": "",
      "ChatModel": "gpt-4o-mini"
    }
  }
}
```

---

## 4. {AppName}.Api/Models/CvRecord.cs

```csharp
namespace {AppName}.Api.Models;

public class CvRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string FileName { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}
```

---

## 5. {AppName}.Api/Models/MatchResult.cs

```csharp
namespace {AppName}.Api.Models;

public class MatchResult
{
    public string CvId { get; set; } = "";
    public string FileName { get; set; } = "";
    public int Score { get; set; }          // 0-100
    public string Summary { get; set; } = "";
    public string[] Strengths { get; set; } = [];
    public string[] Gaps { get; set; } = [];
}
```

---

## 6. {AppName}.Api/Models/MatchResponse.cs

```csharp
namespace {AppName}.Api.Models;

public class MatchResponse
{
    public string JobFileName { get; set; } = "";
    public string JobSummary { get; set; } = "";
    public List<MatchResult> Results { get; set; } = [];
}
```

---

## 7. {AppName}.Api/Services/CvStore.cs

```csharp
namespace {AppName}.Api.Services;

using {AppName}.Api.Models;

public class CvStore
{
    private readonly List<CvRecord> _cvs = [];
    private readonly Lock _lock = new();

    public void Add(CvRecord cv)
    {
        lock (_lock) _cvs.Add(cv);
    }

    public void Remove(string id)
    {
        lock (_lock) _cvs.RemoveAll(c => c.Id == id);
    }

    public List<CvRecord> GetAll()
    {
        lock (_lock) return [.._cvs];
    }

    public void Clear()
    {
        lock (_lock) _cvs.Clear();
    }
}
```

---

## 8. {AppName}.Api/Services/PdfParserService.cs

```csharp
namespace {AppName}.Api.Services;

using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;

public class PdfParserService
{
    public string ExtractText(Stream pdfStream)
    {
        using var reader = new PdfReader(pdfStream);
        using var doc = new PdfDocument(reader);
        var sb = new System.Text.StringBuilder();
        for (int i = 1; i <= doc.GetNumberOfPages(); i++)
            sb.AppendLine(PdfTextExtractor.GetTextFromPage(doc.GetPage(i)));
        return sb.ToString();
    }
}
```

---

## 9. {AppName}.Api/Services/AiMatchingService.cs

```csharp
namespace {AppName}.Api.Services;

using System.Text;
using System.Text.Json;
using {AppName}.Api.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

public class AiMatchingService(IConfiguration config, IHttpClientFactory httpFactory, ILogger<AiMatchingService> logger)
{
    private static readonly JsonSerializerOptions _json = new() { PropertyNameCaseInsensitive = true };

    public async Task<MatchResult> ScoreCvAsync(CvRecord cv, string jobText, CancellationToken ct = default)
    {
        var prompt = $"""
            You are a recruitment expert. Score this CV against the job description.

            JOB DESCRIPTION:
            {jobText[..Math.Min(2000, jobText.Length)]}

            CANDIDATE CV:
            {cv.Text[..Math.Min(3000, cv.Text.Length)]}

            Respond ONLY with valid JSON in this exact format (no markdown, no extra text):
            {{
              "score": 75,
              "summary": "One sentence summary",
              "strengths": ["strength 1", "strength 2"],
              "gaps": ["gap 1", "gap 2"]
            }}
            """;

        var rawJson = await CallLlmAsync(prompt, ct);

        try
        {
            var parsed = JsonSerializer.Deserialize<LlmMatchOutput>(rawJson, _json)!;
            return new MatchResult
            {
                CvId = cv.Id,
                FileName = cv.FileName,
                Score = Math.Clamp(parsed.Score, 0, 100),
                Summary = parsed.Summary,
                Strengths = parsed.Strengths,
                Gaps = parsed.Gaps
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to parse LLM response for {File}", cv.FileName);
            return new MatchResult { CvId = cv.Id, FileName = cv.FileName, Score = 0, Summary = "Parse error" };
        }
    }

    private async Task<string> CallLlmAsync(string prompt, CancellationToken ct)
    {
        var provider = config["AI:Provider"] ?? "Ollama";

        if (provider == "OpenAI")
            return await CallOpenAiAsync(prompt, ct);
        else
            return await CallOllamaAsync(prompt, ct);
    }

    private async Task<string> CallOllamaAsync(string prompt, CancellationToken ct)
    {
        var baseUrl = config["AI:Ollama:BaseUrl"] ?? "http://localhost:11434";
        var model = config["AI:Ollama:ChatModel"] ?? "qwen2.5:1.5b";
        var http = httpFactory.CreateClient("Ollama");

        var body = JsonSerializer.Serialize(new
        {
            model,
            prompt,
            stream = false,
            format = "json"
        });

        var response = await http.PostAsync($"{baseUrl}/api/generate",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("response").GetString() ?? "{}";
    }

    private async Task<string> CallOpenAiAsync(string prompt, CancellationToken ct)
    {
        var apiKey = config["AI:OpenAI:ApiKey"] ?? throw new InvalidOperationException("OpenAI ApiKey missing");
        var model = config["AI:OpenAI:ChatModel"] ?? "gpt-4o-mini";
        var http = httpFactory.CreateClient("OpenAI");
        http.DefaultRequestHeaders.Authorization = new("Bearer", apiKey);

        var body = JsonSerializer.Serialize(new
        {
            model,
            messages = new[] { new { role = "user", content = prompt } },
            response_format = new { type = "json_object" }
        });

        var response = await http.PostAsync("https://api.openai.com/v1/chat/completions",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? "{}";
    }

    private record LlmMatchOutput(int Score, string Summary, string[] Strengths, string[] Gaps);
}
```

---

## 10. {AppName}.Api/Controllers/CvsController.cs

```csharp
namespace {AppName}.Api.Controllers;

using {AppName}.Api.Models;
using {AppName}.Api.Services;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/cvs")]
public class CvsController(CvStore store, PdfParserService parser) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CvRecord>> Upload(IFormFile file)
    {
        if (file.Length == 0) return BadRequest("Empty file.");
        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Only PDF files are accepted.");

        await using var stream = file.OpenReadStream();
        var text = parser.ExtractText(stream);

        var cv = new CvRecord { FileName = file.FileName, Text = text };
        store.Add(cv);
        return Ok(cv);
    }

    [HttpGet]
    public ActionResult<List<CvRecord>> GetAll() =>
        Ok(store.GetAll().Select(c => new { c.Id, c.FileName, c.UploadedAt }));

    [HttpDelete("{id}")]
    public IActionResult Delete(string id)
    {
        store.Remove(id);
        return NoContent();
    }

    [HttpDelete]
    public IActionResult Clear()
    {
        store.Clear();
        return NoContent();
    }
}
```

---

## 11. {AppName}.Api/Controllers/MatchController.cs

```csharp
namespace {AppName}.Api.Controllers;

using {AppName}.Api.Models;
using {AppName}.Api.Services;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/match")]
public class MatchController(CvStore store, PdfParserService parser, AiMatchingService ai) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<MatchResponse>> Match(IFormFile jobFile, CancellationToken ct)
    {
        if (jobFile.Length == 0) return BadRequest("Empty file.");

        await using var stream = jobFile.OpenReadStream();
        var jobText = parser.ExtractText(stream);

        var cvs = store.GetAll();
        if (cvs.Count == 0) return BadRequest("No CVs uploaded yet.");

        // Score all CVs concurrently (cap at 5 parallel to avoid LLM overload)
        var semaphore = new SemaphoreSlim(5);
        var tasks = cvs.Select(async cv =>
        {
            await semaphore.WaitAsync(ct);
            try { return await ai.ScoreCvAsync(cv, jobText, ct); }
            finally { semaphore.Release(); }
        });

        var results = await Task.WhenAll(tasks);

        return Ok(new MatchResponse
        {
            JobFileName = jobFile.FileName,
            JobSummary = jobText[..Math.Min(200, jobText.Length)] + "...",
            Results = [..results.OrderByDescending(r => r.Score)]
        });
    }
}
```

---

## 12. {AppName}.Api/Program.cs

```csharp
using {AppName}.Api.Services;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddCors(o => o.AddPolicy("Any", p =>
    p.SetIsOriginAllowed(_ => true).AllowAnyMethod().AllowAnyHeader()));

builder.Services.AddSingleton<CvStore>();
builder.Services.AddSingleton<PdfParserService>();
builder.Services.AddScoped<AiMatchingService>();

var ollamaTimeout = builder.Configuration.GetValue<int>("AI:Ollama:TimeoutMinutes", 5);
builder.Services.AddHttpClient("Ollama", c => c.Timeout = TimeSpan.FromMinutes(ollamaTimeout));
builder.Services.AddHttpClient("OpenAI");

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(o => o.Title = "{AppName} API");
}

app.UseCors("Any");
app.UseAuthorization();
app.MapControllers();
app.Run();
```

---

## 13. {AppName}.Client/wwwroot/appsettings.json

```json
{
  "ApiBaseUrl": "https://localhost:7022"
}
```

---

## 14. {AppName}.Client/Program.cs

```csharp
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using {AppName}.Client;
using {AppName}.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBase = builder.Configuration["ApiBaseUrl"] ?? "https://localhost:7022";
builder.Services.AddScoped(_ => new HttpClient
{
    BaseAddress = new Uri(apiBase),
    Timeout = TimeSpan.FromMinutes(10)
});

builder.Services.AddScoped<MatchApiService>();

await builder.Build().RunAsync();
```

---

## 15. {AppName}.Client/Services/MatchApiService.cs

```csharp
namespace {AppName}.Client.Services;

using System.Net.Http.Json;
using System.Text.Json.Serialization;

public class MatchApiService(HttpClient http)
{
    public async Task<UploadedCv[]> GetCvsAsync() =>
        await http.GetFromJsonAsync<UploadedCv[]>("api/cvs") ?? [];

    public async Task<string> UploadCvAsync(IBrowserFile file)
    {
        using var content = new MultipartFormDataContent();
        using var stream = file.OpenReadStream(maxAllowedSize: 10 * 1024 * 1024);
        content.Add(new StreamContent(stream), "file", file.Name);
        var response = await http.PostAsync("api/cvs", content);
        return response.IsSuccessStatusCode ? "OK" : await response.Content.ReadAsStringAsync();
    }

    public async Task<MatchResponse?> MatchAsync(IBrowserFile jobFile)
    {
        using var content = new MultipartFormDataContent();
        using var stream = jobFile.OpenReadStream(maxAllowedSize: 10 * 1024 * 1024);
        content.Add(new StreamContent(stream), "jobFile", jobFile.Name);
        var response = await http.PostAsync("api/match", content);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MatchResponse>();
    }

    public async Task DeleteCvAsync(string id) =>
        await http.DeleteAsync($"api/cvs/{id}");

    public async Task ClearCvsAsync() =>
        await http.DeleteAsync("api/cvs");
}

public record UploadedCv(string Id, string FileName, DateTime UploadedAt);

public record MatchResponse(
    string JobFileName,
    string JobSummary,
    MatchResult[] Results);

public record MatchResult(
    string CvId,
    string FileName,
    int Score,
    string Summary,
    string[] Strengths,
    string[] Gaps);
```

---

## 16. {AppName}.Client/Pages/Home.razor

```razor
@page "/"
@inject MatchApiService Api

<PageTitle>CV Matcher</PageTitle>

<div style="max-width:860px;margin:2rem auto;font-family:sans-serif">
    <h1 style="color:#2563eb">CV ↔ Job Matcher</h1>

    <!-- Upload CVs -->
    <section style="background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:1.5rem;margin-bottom:1.5rem">
        <h2 style="margin-top:0">1. Upload CVs</h2>
        <InputFile OnChange="OnCvsSelected" multiple accept=".pdf"
                   style="display:block;margin-bottom:.75rem" />
        @if (_uploadingCv)
        {
            <p style="color:#6b7280">Uploading...</p>
        }
        @if (_cvs.Length > 0)
        {
            <table style="width:100%;border-collapse:collapse;font-size:.875rem">
                <thead><tr style="background:#e2e8f0">
                    <th style="text-align:left;padding:.5rem">File</th>
                    <th style="text-align:left;padding:.5rem">Uploaded</th>
                    <th style="padding:.5rem"></th>
                </tr></thead>
                <tbody>
                @foreach (var cv in _cvs)
                {
                    <tr style="border-top:1px solid #e2e8f0">
                        <td style="padding:.5rem">@cv.FileName</td>
                        <td style="padding:.5rem">@cv.UploadedAt.ToLocalTime().ToString("HH:mm:ss")</td>
                        <td style="padding:.5rem">
                            <button @onclick="() => DeleteCv(cv.Id)"
                                    style="color:#ef4444;background:none;border:none;cursor:pointer">✕</button>
                        </td>
                    </tr>
                }
                </tbody>
            </table>
            <button @onclick="ClearAll" style="margin-top:.75rem;color:#6b7280;background:none;border:1px solid #d1d5db;padding:.25rem .75rem;border-radius:4px;cursor:pointer">
                Clear all
            </button>
        }
    </section>

    <!-- Match against job -->
    <section style="background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:1.5rem;margin-bottom:1.5rem">
        <h2 style="margin-top:0">2. Upload Job Description & Match</h2>
        <InputFile OnChange="OnJobSelected" accept=".pdf" style="display:block;margin-bottom:.75rem" />
        <button @onclick="RunMatch" disabled="@(_jobFile is null || _matching || _cvs.Length == 0)"
                style="background:#2563eb;color:#fff;border:none;padding:.6rem 1.5rem;border-radius:6px;cursor:pointer;font-size:1rem">
            @(_matching ? "Matching…" : "Match CVs")
        </button>
        @if (_cvs.Length == 0)
        {
            <p style="color:#9ca3af;font-size:.875rem;margin-top:.5rem">Upload at least one CV first.</p>
        }
    </section>

    <!-- Results -->
    @if (_result is not null)
    {
        <section>
            <h2>Results for: <em>@_result.JobFileName</em></h2>
            @foreach (var r in _result.Results)
            {
                var color = r.Score >= 70 ? "#16a34a" : r.Score >= 40 ? "#d97706" : "#ef4444";
                <div style="border:1px solid #e2e8f0;border-radius:8px;padding:1rem;margin-bottom:1rem">
                    <div style="display:flex;align-items:center;gap:1rem;margin-bottom:.5rem">
                        <span style="font-size:1.75rem;font-weight:700;color:@color">@r.Score</span>
                        <span style="font-weight:600">@r.FileName</span>
                    </div>
                    <p style="color:#374151;margin:.25rem 0">@r.Summary</p>
                    @if (r.Strengths.Length > 0)
                    {
                        <p style="color:#16a34a;font-size:.875rem;margin:.25rem 0">
                            ✓ @string.Join(" · ", r.Strengths)
                        </p>
                    }
                    @if (r.Gaps.Length > 0)
                    {
                        <p style="color:#ef4444;font-size:.875rem;margin:.25rem 0">
                            ✗ @string.Join(" · ", r.Gaps)
                        </p>
                    }
                </div>
            }
        </section>
    }

    @if (!string.IsNullOrEmpty(_error))
    {
        <p style="color:#ef4444;background:#fef2f2;padding:.75rem;border-radius:6px">@_error</p>
    }
</div>

@code {
    UploadedCv[] _cvs = [];
    IBrowserFile? _jobFile;
    MatchResponse? _result;
    bool _uploadingCv, _matching;
    string _error = "";

    protected override async Task OnInitializedAsync() => await RefreshCvs();

    async Task RefreshCvs() => _cvs = await Api.GetCvsAsync();

    async Task OnCvsSelected(InputFileChangeEventArgs e)
    {
        _uploadingCv = true; _error = "";
        foreach (var f in e.GetMultipleFiles(20))
        {
            var r = await Api.UploadCvAsync(f);
            if (r != "OK") _error += $"{f.Name}: {r}\n";
        }
        await RefreshCvs();
        _uploadingCv = false;
    }

    void OnJobSelected(InputFileChangeEventArgs e) => _jobFile = e.File;

    async Task RunMatch()
    {
        if (_jobFile is null) return;
        _matching = true; _result = null; _error = "";
        try { _result = await Api.MatchAsync(_jobFile); }
        catch (Exception ex) { _error = ex.Message; }
        _matching = false;
    }

    async Task DeleteCv(string id) { await Api.DeleteCvAsync(id); await RefreshCvs(); }
    async Task ClearAll() { await Api.ClearCvsAsync(); await RefreshCvs(); }
}
```

---

## 17. {AppName}.Client/App.razor

```razor
<Router AppAssembly="typeof(App).Assembly">
    <Found Context="routeData">
        <RouteView RouteData="routeData" DefaultLayout="typeof(Layout.MainLayout)" />
    </Found>
</Router>
```

---

## 18. {AppName}.Client/Layout/MainLayout.razor

```razor
@inherits LayoutComponentBase
@Body
```

---

## 19. {AppName}.Client/_Imports.razor

```razor
@using System.Net.Http
@using System.Net.Http.Json
@using Microsoft.AspNetCore.Components.Forms
@using Microsoft.AspNetCore.Components.Routing
@using Microsoft.AspNetCore.Components.Web
@using Microsoft.AspNetCore.Components.WebAssembly.Http
@using Microsoft.JSInterop
@using {AppName}.Client
@using {AppName}.Client.Services
```

---

## 20. {AppName}.Client/wwwroot/index.html

```html
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>{AppName}</title>
    <base href="/" />
</head>
<body>
    <div id="app">Loading...</div>
    <script src="_framework/blazor.webassembly.js"></script>
</body>
</html>
```
