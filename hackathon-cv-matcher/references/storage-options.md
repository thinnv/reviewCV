# Storage Options

Three interchangeable implementations for `CvStoreService`. Pick one at the start — do **not** switch mid-hackathon.

---

## Option A — In-Memory (1.5h, no persistence)

**Use when:** ≤20 CVs, demo only, no Ollama embedding needed.  
**Matching strategy:** Send both texts to LLM → get score 0-100 + explanation.

### A1. No AppHost needed. Skip to blueprint directly.

### A2. CvStoreService.cs (in-memory)

```csharp
namespace {AppName}.Api.Services;
using {AppName}.Api.Models;

public class CvStoreService
{
    private readonly List<CvRecord> _cvs = [];
    private readonly Lock _lock = new();

    public void Add(CvRecord cv)       { lock (_lock) _cvs.Add(cv); }
    public void Remove(string id)      { lock (_lock) _cvs.RemoveAll(c => c.Id == id); }
    public void Clear()                { lock (_lock) _cvs.Clear(); }
    public List<CvRecord> GetAll()     { lock (_lock) return [.._cvs]; }

    // Semantic search not needed — LLM scores each CV directly
    public List<CvRecord> Search(int topK) => GetAll().Take(topK).ToList();
}
```

### A3. Program.cs registration

```csharp
builder.Services.AddSingleton<CvStoreService>();
```

### A4. MatchController.cs (LLM scoring, no embeddings)

```csharp
[HttpPost]
public async Task<ActionResult<MatchResponse>> Match(IFormFile jobFile, CancellationToken ct)
{
    await using var stream = jobFile.OpenReadStream();
    var jobText = parser.ExtractText(stream);

    var cvs = store.GetAll();
    if (cvs.Count == 0) return BadRequest("No CVs uploaded yet.");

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
        Results = [..results.OrderByDescending(r => r.Score)]
    });
}
```

---

## Option B — Qdrant + .NET Aspire (2h, recommended)

**Use when:** Semantic search, persistent storage, scalable to hundreds of CVs.  
**Matching strategy:** Embed CV → store in Qdrant. Embed job → vector search → return ranked CVs by cosine similarity. Optional LLM rerank of top 5.

### B1. AppHost .csproj

```xml
<Project Sdk="Aspire.AppHost.Sdk/13.1.2">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Aspire.Hosting.Qdrant" Version="13.1.2" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\{AppName}.Api\{AppName}.Api.csproj" />
    <ProjectReference Include="..\{AppName}.Client\{AppName}.Client.csproj" />
  </ItemGroup>
</Project>
```

### B2. AppHost.cs

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var qdrant = builder.AddQdrant("qdrant")
    .WithDataVolume("{appname}-qdrant-data")
    .WithLifetime(ContainerLifetime.Persistent);

var api = builder.AddProject<Projects.{AppName}_Api>("api")
    .WithReference(qdrant)
    .WaitFor(qdrant)
    .WithExternalHttpEndpoints();

builder.AddProject<Projects.{AppName}_Client>("client")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints();

builder.Build().Run();
```

### B3. Api .csproj — add Qdrant + Aspire packages

```xml
<PackageReference Include="Aspire.Qdrant.Client" Version="13.1.2" />
```
Also add ServiceDefaults reference:
```xml
<ProjectReference Include="..\{AppName}.ServiceDefaults\{AppName}.ServiceDefaults.csproj" />
```

### B4. EmbeddingService.cs

```csharp
namespace {AppName}.Api.Services;

using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

public class EmbeddingService(IHttpClientFactory httpFactory, IConfiguration config)
{
    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        var baseUrl = config["AI:Ollama:BaseUrl"] ?? "http://localhost:11434";
        var model = config["AI:Ollama:EmbeddingModel"] ?? "snowflake-arctic-embed";
        var http = httpFactory.CreateClient("Ollama");

        var body = JsonSerializer.Serialize(new { model, prompt = text[..Math.Min(4000, text.Length)] });
        var response = await http.PostAsync($"{baseUrl}/api/embeddings",
            new StringContent(body, Encoding.UTF8, "application/json"), ct);

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("embedding")
            .EnumerateArray()
            .Select(e => e.GetSingle())
            .ToArray();
    }
}
```

### B5. CvStoreService.cs (Qdrant)

```csharp
namespace {AppName}.Api.Services;

using {AppName}.Api.Models;
using Qdrant.Client;
using Qdrant.Client.Grpc;

public class CvStoreService(QdrantClient qdrant, EmbeddingService embedding)
{
    private const string Collection = "cvs";
    private const ulong VectorSize = 1024; // snowflake-arctic-embed dimension

    public async Task InitAsync()
    {
        var collections = await qdrant.ListCollectionsAsync();
        if (collections.Any(c => c == Collection)) return;

        await qdrant.CreateCollectionAsync(Collection, new VectorsConfig
        {
            Params = new VectorParams { Size = VectorSize, Distance = Distance.Cosine }
        });
    }

    public async Task AddAsync(CvRecord cv, CancellationToken ct = default)
    {
        var vector = await embedding.EmbedAsync(cv.Text, ct);
        await qdrant.UpsertAsync(Collection,
        [
            new PointStruct
            {
                Id = new PointId { Uuid = cv.Id },
                Vectors = vector,
                Payload =
                {
                    ["fileName"] = cv.FileName,
                    ["text"]     = cv.Text,
                    ["uploadedAt"] = cv.UploadedAt.ToString("O")
                }
            }
        ]);
    }

    public async Task<List<CvRecord>> SearchAsync(float[] jobVector, int topK = 20)
    {
        var hits = await qdrant.SearchAsync(Collection, jobVector, limit: (ulong)topK);
        return hits.Select(h => new CvRecord
        {
            Id         = h.Id.Uuid,
            FileName   = h.Payload["fileName"].StringValue,
            Text       = h.Payload["text"].StringValue,
            Score      = (float)h.Score,
            UploadedAt = DateTime.Parse(h.Payload["uploadedAt"].StringValue)
        }).ToList();
    }

    public async Task<List<CvRecord>> GetAllAsync()
    {
        var points = await qdrant.ScrollAsync(Collection, limit: 500);
        return points.Result.Select(p => new CvRecord
        {
            Id         = p.Id.Uuid,
            FileName   = p.Payload["fileName"].StringValue,
            Text       = p.Payload["text"].StringValue,
            UploadedAt = DateTime.Parse(p.Payload["uploadedAt"].StringValue)
        }).ToList();
    }

    public async Task RemoveAsync(string id) =>
        await qdrant.DeleteAsync(Collection, new[] { new PointId { Uuid = id } });

    public async Task ClearAsync() =>
        await qdrant.DeleteCollectionAsync(Collection);
}
```

### B6. CvRecord.cs — add Score field for search results

```csharp
public class CvRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string FileName { get; set; } = "";
    public string Text { get; set; } = "";
    public float Score { get; set; }        // populated by Qdrant search
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}
```

### B7. MatchController.cs (Qdrant path — embed → search → rerank)

```csharp
[HttpPost]
public async Task<ActionResult<MatchResponse>> Match(IFormFile jobFile, CancellationToken ct)
{
    await using var stream = jobFile.OpenReadStream();
    var jobText = parser.ExtractText(stream);

    // Embed job description
    var jobVector = await embedding.EmbedAsync(jobText, ct);

    // Semantic search in Qdrant (fast, scales to thousands of CVs)
    var topCvs = await store.SearchAsync(jobVector, topK: 20);
    if (topCvs.Count == 0) return BadRequest("No CVs uploaded yet.");

    // Optional LLM rerank of top 5 (remove if no Ollama)
    var reranked = new List<MatchResult>();
    foreach (var cv in topCvs.Take(5))
    {
        var result = await ai.ScoreCvAsync(cv, jobText, ct);
        result.VectorScore = cv.Score;  // preserve semantic score
        reranked.Add(result);
    }
    // Append remaining hits (no LLM rerank, use vector score)
    foreach (var cv in topCvs.Skip(5))
        reranked.Add(new MatchResult { CvId = cv.Id, FileName = cv.FileName, Score = (int)(cv.Score * 100), VectorScore = cv.Score, Summary = "Semantic match" });

    return Ok(new MatchResponse
    {
        JobFileName = jobFile.FileName,
        Results = [..reranked.OrderByDescending(r => r.Score)]
    });
}
```

### B8. Program.cs additions for Qdrant

```csharp
builder.AddServiceDefaults();           // Aspire service defaults
builder.AddQdrantClient("qdrant");      // Aspire-managed Qdrant
builder.Services.AddSingleton<EmbeddingService>();
builder.Services.AddSingleton<CvStoreService>();

// On startup — initialize Qdrant collection
var app = builder.Build();
await app.Services.GetRequiredService<CvStoreService>().InitAsync();
```

### B9. appsettings.json — add Ollama embedding model

```json
"AI": {
  "Ollama": {
    "BaseUrl": "http://localhost:11434",
    "ChatModel": "qwen2.5:1.5b",
    "EmbeddingModel": "snowflake-arctic-embed",
    "TimeoutMinutes": 5
  }
}
```

---

## Option C — PostgreSQL pgvector + .NET Aspire (2.5h)

**Use when:** You need SQL queries + relational data alongside vectors (e.g. filter by date, metadata, join with other tables).  
**Matching strategy:** Store CV text + pgvector embedding. SQL cosine similarity query to find top matches.

### C1. AppHost .csproj

```xml
<Project Sdk="Aspire.AppHost.Sdk/13.1.2">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Aspire.Hosting.PostgreSQL" Version="13.1.2" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\{AppName}.Api\{AppName}.Api.csproj" />
    <ProjectReference Include="..\{AppName}.Client\{AppName}.Client.csproj" />
  </ItemGroup>
</Project>
```

### C2. AppHost.cs

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("{appname}-pg-data")
    .WithLifetime(ContainerLifetime.Persistent)
    .AddDatabase("{appname}db");

var api = builder.AddProject<Projects.{AppName}_Api>("api")
    .WithReference(postgres)
    .WaitFor(postgres)
    .WithExternalHttpEndpoints();

builder.AddProject<Projects.{AppName}_Client>("client")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints();

builder.Build().Run();
```

### C3. Api .csproj — add pgvector + EF packages

```xml
<PackageReference Include="Aspire.Npgsql.EntityFrameworkCore.PostgreSQL" Version="13.1.2" />
<PackageReference Include="Pgvector.EntityFrameworkCore" Version="0.3.1" />
<PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.3">
  <PrivateAssets>all</PrivateAssets>
  <IncludeAssets>runtime; build; native; contentfiles; analyzers</IncludeAssets>
</PackageReference>
```

### C4. CvRecord.cs (EF entity with pgvector)

```csharp
using Pgvector;

namespace {AppName}.Api.Models;

public class CvRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = "";
    public string Text { get; set; } = "";
    public Vector? Embedding { get; set; }      // pgvector column
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public float Score { get; set; }            // computed at query time
}
```

### C5. AppDbContext.cs

```csharp
namespace {AppName}.Api.Data;

using {AppName}.Api.Models;
using Microsoft.EntityFrameworkCore;
using Pgvector.EntityFrameworkCore;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<CvRecord> Cvs => Set<CvRecord>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.HasPostgresExtension("vector");
        mb.Entity<CvRecord>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Embedding).HasColumnType("vector(1024)");
        });
    }
}
```

### C6. CvStoreService.cs (PostgreSQL pgvector)

```csharp
namespace {AppName}.Api.Services;

using {AppName}.Api.Data;
using {AppName}.Api.Models;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

public class CvStoreService(AppDbContext db, EmbeddingService embedding)
{
    public async Task InitAsync() => await db.Database.MigrateAsync();

    public async Task AddAsync(CvRecord cv, CancellationToken ct = default)
    {
        var vec = await embedding.EmbedAsync(cv.Text, ct);
        cv.Embedding = new Vector(vec);
        db.Cvs.Add(cv);
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<CvRecord>> SearchAsync(float[] jobVector, int topK = 20)
    {
        var queryVec = new Vector(jobVector);
        // Cosine distance (lower = more similar), order ascending
        return await db.Cvs
            .OrderBy(c => c.Embedding!.CosineDistance(queryVec))
            .Take(topK)
            .ToListAsync();
    }

    public async Task<List<CvRecord>> GetAllAsync() =>
        await db.Cvs.OrderByDescending(c => c.UploadedAt).ToListAsync();

    public async Task RemoveAsync(Guid id)
    {
        var cv = await db.Cvs.FindAsync(id);
        if (cv != null) { db.Cvs.Remove(cv); await db.SaveChangesAsync(); }
    }

    public async Task ClearAsync()
    {
        db.Cvs.RemoveRange(db.Cvs);
        await db.SaveChangesAsync();
    }
}
```

### C7. Program.cs additions for PostgreSQL

```csharp
builder.AddServiceDefaults();
builder.AddNpgsqlDbContext<AppDbContext>("{appname}db");   // Aspire-managed connection
builder.Services.AddSingleton<EmbeddingService>();
builder.Services.AddScoped<CvStoreService>();

var app = builder.Build();
// Apply EF migrations + enable pgvector extension
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.ExecuteSqlRawAsync("CREATE EXTENSION IF NOT EXISTS vector;");
    await db.Database.MigrateAsync();
}
```

### C8. Create EF migration (run once after scaffolding)

```powershell
cd src/{AppName}.Api
dotnet ef migrations add Initial --output-dir Data/Migrations
```

---

## Comparison Summary

| | In-Memory | Qdrant | PostgreSQL pgvector |
|--|-----------|--------|---------------------|
| Setup time | 0 min | +30 min | +60 min |
| Persistence | ✗ | ✓ | ✓ |
| Semantic search | via LLM | native | via SQL |
| Scales to 1000+ CVs | ✗ | ✓ | ✓ |
| SQL queries / filters | ✗ | ✗ | ✓ |
| Schema / migration | none | none | required |
| Hackathon recommendation | ≤20 CVs | **best choice** | if SQL needed |
