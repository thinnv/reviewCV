# Execution Checklist

Three timing tracks — pick one based on storage choice:

| Track | Storage | Time |
|-------|---------|------|
| **A** | In-memory | 1.5h |
| **B** | Qdrant + Aspire | 2h |
| **C** | PostgreSQL pgvector + Aspire | 2.5h |

Execute in strict order. Do NOT add features mid-run. Ship first, enhance after.

---

## Phase 0 — Setup (all tracks: 0:00–0:10)

- [ ] `mkdir {AppName} && cd {AppName}`
- [ ] `dotnet new sln -n {AppName}`
- [ ] `dotnet new webapi -n {AppName}.Api -o src/{AppName}.Api`
- [ ] `dotnet new blazorwasm -n {AppName}.Client -o src/{AppName}.Client`
- [ ] **Track B/C only:** `dotnet new aspire-apphost -n {AppName}.AppHost -o src/{AppName}.AppHost`
- [ ] **Track B/C only:** `dotnet new aspire-servicedefaults -n {AppName}.ServiceDefaults -o src/{AppName}.ServiceDefaults`
- [ ] Add all projects: `dotnet sln add src/**/*.csproj`
- [ ] Verify: `dotnet build` → 0 errors

---

## Phase 1 — AppHost (Track B/C only: 0:10–0:20)

- [ ] Replace `{AppName}.AppHost.csproj` → storage-options.md §B1 or §C1
- [ ] Write `AppHost.cs` → storage-options.md §B2 or §C2
- [ ] `dotnet build src/{AppName}.AppHost` → 0 errors

---

## Phase 2 — API Core (0:10 track A / 0:20 tracks B&C — duration ~35 min)

### Step 1: .csproj files
- [ ] `{AppName}.Api.csproj` → blueprint §1 (+ add storage packages from storage-options.md)
- [ ] `{AppName}.Client.csproj` → blueprint §2
- [ ] `dotnet restore`

### Step 2: Models (~5 min)
- [ ] `src/{AppName}.Api/Models/CvRecord.cs` → blueprint §4 (Qdrant/PG: use §B6 or §C4 from storage-options.md)
- [ ] `src/{AppName}.Api/Models/MatchResult.cs` → blueprint §5 (add `VectorScore` field for B/C)
- [ ] `src/{AppName}.Api/Models/MatchResponse.cs` → blueprint §6

### Step 3: Services (~20 min)
- [ ] **Track A:** `Services/CvStoreService.cs` → storage-options.md §A2
- [ ] **Track B:** `Services/EmbeddingService.cs` → storage-options.md §B4
- [ ] **Track B:** `Services/CvStoreService.cs` → storage-options.md §B5
- [ ] **Track C:** `Services/EmbeddingService.cs` → storage-options.md §B4 (same)
- [ ] **Track C:** `Data/AppDbContext.cs` → storage-options.md §C5
- [ ] **Track C:** `Services/CvStoreService.cs` → storage-options.md §C6
- [ ] `Services/PdfParserService.cs` → blueprint §8 (all tracks)
- [ ] `Services/AiMatchingService.cs` → blueprint §9 (all tracks, needed for LLM rerank)

### Step 4: Controllers (~5 min)
- [ ] `Controllers/CvsController.cs` → blueprint §10
- [ ] `Controllers/MatchController.cs`
  - Track A → blueprint §11
  - Track B → storage-options.md §B7
  - Track C → same as B7 but replace `store.SearchAsync` with C6 implementation

### Step 5: Program.cs + appsettings
- [ ] **Track A:** `Program.cs` → blueprint §12
- [ ] **Track B:** `Program.cs` → blueprint §12 + add storage-options.md §B8
- [ ] **Track C:** `Program.cs` → blueprint §12 + add storage-options.md §C7
- [ ] `appsettings.json` → blueprint §3 (+ §B9 for B/C Ollama embedding model)
- [ ] `dotnet build src/{AppName}.Api` → **must be 0 errors before continuing**

---

## Phase 3 — EF Migration (Track C only: +0:10)

```powershell
cd src/{AppName}.Api
dotnet ef migrations add Initial --output-dir Data/Migrations
```
- [ ] Verify migration file created in `Data/Migrations/`

---

## Phase 4 — Blazor Client (all tracks: ~30 min)

- [ ] `{AppName}.Client/Program.cs` → blueprint §14
- [ ] `{AppName}.Client/wwwroot/appsettings.json` → blueprint §13
- [ ] Create `Services/` folder
- [ ] `Services/MatchApiService.cs` → blueprint §15
- [ ] `App.razor` → blueprint §17
- [ ] `Layout/MainLayout.razor` → blueprint §18
- [ ] `_Imports.razor` → blueprint §19
- [ ] `wwwroot/index.html` → blueprint §20
- [ ] `Pages/Home.razor` → blueprint §16
- [ ] `dotnet build src/{AppName}.Client` → 0 errors

---

## Phase 5 — Run & Test

### Start dependencies
- [ ] **Track B:** Ensure Docker Desktop is running
- [ ] **Track A/B/C:** Confirm Ollama running: `ollama list`
- [ ] If model missing: `ollama pull qwen2.5:1.5b ; ollama pull snowflake-arctic-embed`

### Run the app
**Tracks A (no Aspire):**
```powershell
# Terminal 1
cd src/{AppName}.Api ; dotnet run
# Terminal 2 — update ApiBaseUrl in Client/wwwroot/appsettings.json first
cd src/{AppName}.Client ; dotnet run
```

**Tracks B & C (Aspire):**
```powershell
cd src/{AppName}.AppHost ; dotnet run
# Aspire dashboard opens automatically — shows API + Client + Qdrant/Postgres URLs
```

### End-to-end test
- [ ] Upload 2–3 CV PDFs → see them listed
- [ ] Upload a Job Description PDF → click "Match CVs"
- [ ] See ranked results (Track B/C: vector scores; Track A: LLM scores)
- [ ] Delete a CV → list updates

### Common fixes

| Error | Fix |
|-------|-----|
| CORS error | `app.UseCors("Any")` must be **before** `app.MapControllers()` |
| 400 "Empty file" | Check `OpenReadStream` call in MatchApiService |
| Qdrant connection refused | Docker not running or Aspire not started |
| pgvector type error | Run `CREATE EXTENSION IF NOT EXISTS vector` first (Program.cs §C7) |
| LLM parse error | Verify Ollama is running and model name matches config |
| Embedding dimension mismatch | `VectorSize` in CvStoreService must match model (1024 for snowflake-arctic-embed) |

---

## If You Finish Early (bonus features)

| Feature | +Time |
|---------|-------|
| Progress spinner during match | +5 min |
| Color-coded score bar | +5 min |
| Show CV text snippet | +10 min |
| Persist job descriptions too (upload + store in same collection) | +15 min |
| Filter by score threshold | +10 min |

---

## Abort Rule

> If stuck on any single item for **>10 min** — simplify, don't refactor. Mock the response and move on.

- [ ] `mkdir {AppName} && cd {AppName}`
- [ ] `dotnet new sln -n {AppName}`
- [ ] `dotnet new webapi -n {AppName}.Api -o src/{AppName}.Api --no-openapi false`
- [ ] `dotnet new blazorwasm -n {AppName}.Client -o src/{AppName}.Client`
- [ ] `dotnet sln add src/{AppName}.Api src/{AppName}.Client`
- [ ] Verify: `dotnet build` → 0 errors

---

## Phase 1 — API Core (0:10–0:45)

### 0:10 — Replace .csproj files
- [ ] `{AppName}.Api.csproj` → from blueprint §1
- [ ] `{AppName}.Client.csproj` → from blueprint §2
- [ ] `dotnet restore`

### 0:15 — Models (3 files, ~5 min)
- [ ] `src/{AppName}.Api/Models/CvRecord.cs` → blueprint §4
- [ ] `src/{AppName}.Api/Models/MatchResult.cs` → blueprint §5
- [ ] `src/{AppName}.Api/Models/MatchResponse.cs` → blueprint §6

### 0:20 — Services (3 files, ~15 min)
- [ ] `src/{AppName}.Api/Services/CvStore.cs` → blueprint §7
- [ ] `src/{AppName}.Api/Services/PdfParserService.cs` → blueprint §8
- [ ] `src/{AppName}.Api/Services/AiMatchingService.cs` → blueprint §9
  > ⚠ Replace `{AppName}` namespace in every file

### 0:35 — Controllers (2 files, ~5 min)
- [ ] `src/{AppName}.Api/Controllers/CvsController.cs` → blueprint §10
- [ ] `src/{AppName}.Api/Controllers/MatchController.cs` → blueprint §11

### 0:40 — Wire up (5 min)
- [ ] `src/{AppName}.Api/Program.cs` → blueprint §12 (replace generated file)
- [ ] `src/{AppName}.Api/appsettings.json` → blueprint §3
- [ ] `dotnet build src/{AppName}.Api` → must be 0 errors before moving on

---

## Phase 2 — Blazor Client (0:45–1:15)

### 0:45 — Client Program.cs (5 min)
- [ ] `src/{AppName}.Client/Program.cs` → blueprint §14 (replace generated file)
- [ ] `src/{AppName}.Client/wwwroot/appsettings.json` → blueprint §13

### 0:50 — Service (5 min)
- [ ] Create `src/{AppName}.Client/Services/` folder
- [ ] `src/{AppName}.Client/Services/MatchApiService.cs` → blueprint §15

### 0:55 — Razor scaffolding (5 min)
- [ ] `src/{AppName}.Client/App.razor` → blueprint §17
- [ ] `src/{AppName}.Client/Layout/MainLayout.razor` → blueprint §18
- [ ] `src/{AppName}.Client/_Imports.razor` → blueprint §19
- [ ] `src/{AppName}.Client/wwwroot/index.html` → blueprint §20

### 1:00 — Home page (15 min)
- [ ] `src/{AppName}.Client/Pages/Home.razor` → blueprint §16
  > This is the only complex file. Copy exactly — all styles are inline, no CSS file needed.
- [ ] `dotnet build src/{AppName}.Client` → 0 errors

---

## Phase 3 — Run & Test (1:15–1:30)

### 1:15 — Start dependencies
- [ ] Confirm Ollama is running: `ollama list`
- [ ] If model missing: `ollama pull qwen2.5:1.5b` (takes 2–5 min)
- [ ] *(Optional for OpenAI)* Set `AI:Provider=OpenAI` and `AI:OpenAI:ApiKey` in appsettings

### 1:18 — Run API
```powershell
cd src/{AppName}.Api
dotnet run
# Note the HTTPS port shown in console (e.g. https://localhost:7022)
```

### 1:20 — Update Client config
- [ ] Set `ApiBaseUrl` in `{AppName}.Client/wwwroot/appsettings.json` to the API HTTPS URL

### 1:21 — Run Client
```powershell
cd src/{AppName}.Client
dotnet run
# Open https://localhost:5001 (or whatever port shown)
```

### 1:23 — End-to-end test
- [ ] Upload 2–3 CV PDFs → see them listed
- [ ] Upload a Job Description PDF → click "Match CVs"
- [ ] See ranked results with scores, strengths, gaps
- [ ] Delete a CV → list updates

### 1:28 — Fix any issues
Common fixes:
- CORS error → check `Program.cs` has `app.UseCors("Any")` **before** `app.MapControllers()`
- 400 "Empty file" → check `InputFile` is using `OpenReadStream` correctly
- LLM parse error → check Ollama is running and model name matches config

---

## If You Finish Early (bonus)

| Feature | +Time |
|---------|-------|
| Progress spinner during match | +5 min |
| Score color bar (CSS width) | +5 min |
| Show CV text preview on hover | +10 min |
| Download match report as JSON | +10 min |
| Multiple jobs comparison | +20 min |

---

## Abort Criteria

If stuck on any single item for >10 min:
1. Simplify — remove the feature, not the architecture
2. Hard-code a mock response and move on
3. Never refactor during the 1.5h window
