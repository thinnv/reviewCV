---
name: hackathon-cv-matcher
description: 'Scaffold a CV-to-Job matching hackathon project in 1.5 hours. No authentication. Upload PDF CVs and a job description, AI ranks all CVs by match score. Use when: hackathon; rapid prototype; CV matching demo; "1.5h project"; "no auth"; "upload PDF and match". Storage options: in-memory (fastest), Qdrant vector DB, or PostgreSQL pgvector via .NET Aspire. Generates complete working code for a 2–3 project solution (API + Blazor WASM + optional AppHost).'
argument-hint: 'Project name, e.g. "CvRanker"'
user-invocable: true
---

# Hackathon CV Matcher Skill

Generates a **complete, working CV-to-Job matching app** in 1.5 hours.

## What Gets Built

```
{AppName}/
  {AppName}.AppHost/   ← .NET Aspire orchestration (Qdrant or PostgreSQL container)
  {AppName}.Api/       ← ASP.NET Core 10 Web API (PDF upload, embed, store, match)
  {AppName}.Client/    ← Blazor WebAssembly (drag-drop upload, ranked results)
```

**Flow:**
1. User uploads CV PDFs → API parses text → embeds via Ollama → stores vectors in Qdrant or PostgreSQL
2. User uploads Job Description PDF → API embeds it → semantic search returns ranked CVs
3. Optional LLM rerank of top results with score + explanation
4. Blazor displays ranked list

**No auth. No migrations needed for Qdrant path.**  
Uses Ollama embeddings + Qdrant (recommended) or PostgreSQL pgvector.

### Storage Choice

| Option | Time | Best for |
|--------|------|---------|
| **In-memory** | 1.5h | ≤20 CVs, demo only, no persistence |
| **Qdrant + Aspire** | 2h | Semantic search, no schema, recommended |
| **PostgreSQL pgvector + Aspire** | 2.5h | SQL queries + vectors, needs EF migration |

---

## How to Use This Skill

### Step 1: Clarify (2 min)

Ask the user:
1. Project name?
2. Storage: **Qdrant** (recommended, vector DB, no schema) / **PostgreSQL pgvector** (SQL + vectors) / **In-memory** (fastest, no persistence)?
3. AI provider: **Ollama** (local, free) or **OpenAI** (needs API key)?
4. Target folder path?

### Step 2: Scaffold

Load [./references/blueprint.md](./references/blueprint.md) for core file contents.  
Load [./references/storage-options.md](./references/storage-options.md) for the chosen storage implementation.  
Load [./references/checklist.md](./references/checklist.md) for the timed execution order.

Create files in this exact order (follow the checklist):

**Core (all storage options)**
1. Solution + project folders (2 or 3 depending on storage)
2. All `.csproj` files
3. `{AppName}.Api/Models/` (3–4 files)
4. `{AppName}.Api/Services/PdfParserService.cs`
5. `{AppName}.Api/Services/EmbeddingService.cs` ← NEW (Qdrant/Postgres paths)
6. `{AppName}.Api/Services/CvStoreService.cs` ← storage-specific implementation
7. `{AppName}.Api/Controllers/CvsController.cs`
8. `{AppName}.Api/Controllers/MatchController.cs`
9. `{AppName}.Api/Program.cs`
10. `{AppName}.Api/appsettings.json`

**If Qdrant or PostgreSQL:**
11. `{AppName}.AppHost/AppHost.cs` + `.csproj`

**Client (all paths)**
12. `{AppName}.Client/Program.cs`
13. `{AppName}.Client/Services/MatchApiService.cs`
14. `{AppName}.Client/Pages/Home.razor`
15. `{AppName}.Client/wwwroot/appsettings.json`

### Step 3: Verify

Run `dotnet build` — should compile with 0 errors.  
Start Ollama: `ollama pull qwen2.5:1.5b` + `ollama pull snowflake-arctic-embed`  
Run API: `dotnet run --project {AppName}.Api`  
Run Client: `dotnet run --project {AppName}.Client`

---

## Rules for This Skill

| Rule | Why |
|------|-----|
| No auth, no `[Authorize]` anywhere | Saves 30+ min |
| No EF Core, no migrations | Saves 20+ min |
| No Aspire AppHost | Saves 15+ min |
| No interfaces — concrete classes only | Saves 10+ min |
| All business logic in Services, not controllers | Keeps controllers clean |
| Singleton `CvStore` for in-memory CV storage | Fine for hackathon, no persistence needed |
| Single `Home.razor` page | No routing complexity |

## References

- [./references/blueprint.md](./references/blueprint.md) — Core files (models, PDF parser, controllers, Blazor UI)
- [./references/storage-options.md](./references/storage-options.md) — Storage implementations: in-memory / Qdrant / PostgreSQL pgvector
- [./references/checklist.md](./references/checklist.md) — Timed execution plan (1.5h / 2h / 2.5h)
