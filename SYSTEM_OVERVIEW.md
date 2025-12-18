# CV Review System - Complete Overview & Guide

## 📋 Table of Contents
- [System Architecture](#system-architecture)
- [Service Components](#service-components)
- [Document Flow](#document-flow)
- [Getting Started](#getting-started)
- [Step-by-Step Usage](#step-by-step-usage)
- [API Reference](#api-reference)
- [Troubleshooting](#troubleshooting)

---

## 🏗️ System Architecture

The CV Review System is a microservices-based application that processes, analyzes, and searches CV/Resume documents using AI and vector embeddings.

```
┌─────────────────────────────────────────────────────────────────────┐
│                         CV Review System                             │
└─────────────────────────────────────────────────────────────────────┘

┌──────────────────┐    ┌──────────────────┐    ┌──────────────────┐
│  DocumentUpload  │───▶│ DocumentParser   │───▶│ EmbeddingService │
│   (Port 7048)    │    │   (Port 7049)    │    │   (Port 7050)    │
└──────────────────┘    └──────────────────┘    └──────────────────┘
         │                      │                         │
         │                      │                         ▼
         │                      │              ┌──────────────────┐
         │                      │              │  VectorService   │
         │                      │              │   (Port 7051)    │
         │                      │              └──────────────────┘
         │                      │                         │
         ▼                      ▼                         ▼
┌─────────────────────────────────────────────────────────────────────┐
│                         QueryService (Port 7052)                     │
│                    (Semantic Search & AI Chat)                       │
└─────────────────────────────────────────────────────────────────────┘
```

---

## 🔧 Service Components

### 1. **DocumentUpload Service** (Port 7048)
- **Purpose**: Handle document upload and storage
- **Features**:
  - Upload CV and Job Description documents
  - Store files in Azure Blob Storage
  - Manage document metadata in SQL Database
  - Support multiple document types (CV, JobDescription)
- **Database**: SQL Server (Documents & Metadata tables)
- **Storage**: Azure Blob Storage

### 2. **DocumentParser Service** (Port 7049)
- **Purpose**: Extract and parse document content
- **Features**:
  - Extract text from PDF, DOCX, TXT files
  - Use AI to extract structured metadata (name, email, skills, experience)
  - Create document chunks for embedding
  - Automatically save parsed metadata back to DocumentUpload
- **AI Models**: OpenAI GPT-4, Azure OpenAI, or Google Gemini

### 3. **EmbeddingService** (Port 7050)
- **Purpose**: Generate vector embeddings from text
- **Features**:
  - Convert text chunks to 1536-dimensional vectors
  - Support multiple embedding models
  - Batch processing for efficiency
- **Models**: OpenAI text-embedding-ada-002, Azure OpenAI

### 4. **VectorService** (Port 7051)
- **Purpose**: Store and search vector embeddings
- **Features**:
  - Store embeddings in Qdrant vector database
  - Perform similarity search
  - Filter by document type (CV/JobDescription)
  - Return top-k similar documents
- **Database**: Qdrant Vector Database

### 5. **QueryService** (Port 7052)
- **Purpose**: Unified search and AI analysis interface
- **Features**:
  - Semantic search across all documents
  - AI-powered chat with document context
  - Document summarization
  - Compare multiple CVs
  - Filter by document type

### 6. **AIAgent Service** (Port 7053)
- **Purpose**: Orchestrate end-to-end document processing
- **Features**:
  - Coordinate all services for complete document processing
  - AI chat with multi-document context
  - Advanced document analysis

---

## 🔄 Document Flow

### Complete Processing Pipeline

```
1. UPLOAD
   ↓
   User uploads CV/JobDescription → DocumentUpload Service
   ├─ Saves file to Azure Blob Storage
   ├─ Creates document record in SQL Database
   ├─ Creates empty metadata record
   └─ Triggers parsing automatically
   
2. PARSE
   ↓
   DocumentParser Service receives document ID
   ├─ Downloads file from DocumentUpload
   ├─ Extracts text (PDF/DOCX/TXT)
   ├─ Uses AI to extract metadata:
   │  • Candidate Name
   │  • Email & Phone
   │  • Years of Experience
   │  • Skills (Technical & Soft)
   │  • Work History
   │  • Education History
   │  • Certifications
   ├─ Saves metadata back to DocumentUpload
   └─ Creates document chunks
   
3. EMBED
   ↓
   EmbeddingService generates vector embeddings
   ├─ Receives document chunks
   ├─ Converts each chunk to 1536-dim vector
   └─ Returns embeddings
   
4. STORE
   ↓
   VectorService stores embeddings
   ├─ Saves vectors to Qdrant database
   ├─ Indexes by document ID and type
   └─ Ready for search
   
5. SEARCH
   ↓
   QueryService performs semantic search
   ├─ Converts search query to embedding
   ├─ Finds similar vectors in Qdrant
   ├─ Retrieves document metadata
   └─ Returns ranked results with scores
```

---

## 🚀 Getting Started

### Prerequisites

1. **.NET 9.0 SDK** or later
2. **SQL Server** (LocalDB or full instance)
3. **Azure Storage Account** or Azurite (local emulator)
4. **Qdrant** (Docker or cloud instance)
5. **AI API Key** (OpenAI, Azure OpenAI, or Google Gemini)

### Installation Steps

#### 1. Clone and Setup

```powershell
# Navigate to solution directory
cd d:\Code\2025\MCP\MCP_ReviewCV\ReviewCVSystem

# Restore dependencies
dotnet restore
```

#### 2. Configure AI Provider

Edit `appsettings.json` in DocumentParser service:

```json
{
  "AI": {
    "Provider": "OpenAI",
    "OpenAI": {
      "ApiKey": "your-openai-api-key",
      "Model": "gpt-4o-mini"
    }
  }
}
```

#### 3. Configure Azure Storage

Edit `appsettings.Development.json` or use Azurite:

```json
{
  "ConnectionStrings": {
    "blobs": "UseDevelopmentStorage=true"
  }
}
```

#### 4. Start Qdrant (Docker)

```powershell
docker run -p 6333:6333 -p 6334:6334 qdrant/qdrant
```

#### 5. Run the Application

```powershell
# Using Aspire AppHost (recommended - starts all services)
dotnet run --project CVReviewSystem.AppHost

# OR start services individually:
dotnet run --project CVReviewSystem.DocumentUpload
dotnet run --project CVReviewSystem.DocumentParser
dotnet run --project CVReviewSystem.EmbeddingService
dotnet run --project CVReviewSystem.VectorService
dotnet run --project CVReviewSystem.QueryService
```

#### 6. Access Swagger UI

- DocumentUpload: http://localhost:7048/swagger
- DocumentParser: http://localhost:7049/swagger
- EmbeddingService: http://localhost:7050/swagger
- VectorService: http://localhost:7051/swagger
- QueryService: http://localhost:7052/swagger

---

## 📝 Step-by-Step Usage

### Scenario 1: Upload and Process a Single CV

#### Step 1: Upload Document

```powershell
# Upload a CV document
curl -X POST http://localhost:7048/api/Documents/upload `
  -F "file=@TestData/SampleCVs/CV_Michael_Anderson_Senior_DotNet.txt" `
  -F "uploadedBy=john.doe@example.com" `
  -F "documentType=CV"
```

**Response:**
```json
{
  "id": "d4e5f6a7-b8c9-4d0e-1f2a-3b4c5d6e7f8g",
  "fileName": "CV_Michael_Anderson_Senior_DotNet.txt",
  "status": "Uploaded",
  "docType": "CV",
  "uploadedAt": "2025-12-18T13:30:00Z"
}
```

**What happens automatically:**
- ✅ File saved to Azure Blob Storage
- ✅ Document record created in database
- ✅ Parsing triggered in background
- ✅ Metadata extraction started

#### Step 2: Wait for Parsing (5-10 seconds)

The system automatically:
1. Downloads the file
2. Extracts text
3. Uses AI to extract metadata
4. Saves metadata back to database

#### Step 3: Check Metadata

```powershell
# Get parsed metadata
curl http://localhost:7048/api/Documents/d4e5f6a7-b8c9-4d0e-1f2a-3b4c5d6e7f8g/metadata
```

**Response:**
```json
{
  "candidateName": "Michael Anderson",
  "email": "michael.anderson@email.com",
  "phone": "+1-555-0123",
  "yearsOfExperience": 8,
  "skills": ["C#", ".NET", "Azure", "SQL Server", "Docker"],
  "technicalSkills": ["ASP.NET Core", "Entity Framework", "Microservices"],
  "softSkills": ["Leadership", "Communication", "Problem Solving"],
  "workHistory": [
    {
      "company": "Tech Corp",
      "position": "Senior .NET Developer",
      "startDate": "2020-01-01",
      "endDate": "Present",
      "description": "Led development of microservices architecture"
    }
  ],
  "educationHistory": [
    {
      "institution": "University of Technology",
      "degree": "Bachelor of Computer Science",
      "graduationYear": 2015
    }
  ],
  "summary": "Experienced .NET developer with 8 years of expertise..."
}
```

#### Step 4: Generate Embeddings

```powershell
# Parse and chunk document (if not done automatically)
curl -X POST http://localhost:7049/api/Parsing/d4e5f6a7-b8c9-4d0e-1f2a-3b4c5d6e7f8g/chunk
```

```powershell
# Generate embeddings
curl -X POST http://localhost:7050/api/Embedding/generate `
  -H "Content-Type: application/json" `
  -d '{"documentId": "d4e5f6a7-b8c9-4d0e-1f2a-3b4c5d6e7f8g"}'
```

#### Step 5: Store Vectors

```powershell
# Store in vector database (usually automatic)
curl -X POST http://localhost:7051/api/Vector/store `
  -H "Content-Type: application/json" `
  -d '{
    "documentId": "d4e5f6a7-b8c9-4d0e-1f2a-3b4c5d6e7f8g",
    "embeddings": [...]
  }'
```

---

### Scenario 2: Search for Candidates

#### Search by Skills and Experience

```powershell
curl -X POST http://localhost:7052/api/Query/semantic `
  -H "Content-Type: application/json" `
  -d '{
    "query": "Senior .NET developer with Azure and microservices experience",
    "maxResults": 10,
    "minScore": 0.7
  }'
```

**Response:**
```json
{
  "results": [
    {
      "documentId": "d4e5f6a7-b8c9-4d0e-1f2a-3b4c5d6e7f8g",
      "fileName": "CV_Michael_Anderson_Senior_DotNet.txt",
      "score": 0.92,
      "docType": "CV",
      "metadata": {
        "candidateName": "Michael Anderson",
        "yearsOfExperience": 8,
        "technicalSkills": ["ASP.NET Core", "Azure", "Microservices"]
      },
      "relevantChunk": "Senior .NET Developer with 8 years of experience..."
    }
  ],
  "query": "Senior .NET developer...",
  "totalResults": 1,
  "processingTimeMs": 156
}
```

---

### Scenario 3: Upload Job Description and Find Matches

#### Step 1: Upload Job Description

```powershell
curl -X POST http://localhost:7048/api/Documents/upload `
  -F "file=@TestData/JobDescriptions/Senior_DotNet_Developer.txt" `
  -F "uploadedBy=hr@company.com" `
  -F "documentType=JobDescription"
```

#### Step 2: Search for Matching CVs

```powershell
# Get the job description content first
$jobDescId = "a1b2c3d4-e5f6-7890-abcd-ef1234567890"

curl -X POST http://localhost:7052/api/Query/semantic `
  -H "Content-Type: application/json" `
  -d "{
    \"query\": \"Find CVs matching job description ${jobDescId}\",
    \"maxResults\": 20,
    \"filters\": {
      \"docType\": \"CV\"
    }
  }"
```

---

### Scenario 4: AI Chat with Document Context

```powershell
curl -X POST http://localhost:7052/api/Query/chat `
  -H "Content-Type: application/json" `
  -d '{
    "message": "What are the key qualifications of Michael Anderson?",
    "contextDocumentId": "d4e5f6a7-b8c9-4d0e-1f2a-3b4c5d6e7f8g"
  }'
```

**Response:**
```json
{
  "response": "Based on the CV, Michael Anderson's key qualifications include:\n\n1. 8 years of experience as a .NET Developer\n2. Strong expertise in ASP.NET Core, Entity Framework, and Microservices\n3. Cloud experience with Azure\n4. Leadership skills - has led development teams\n5. Bachelor's degree in Computer Science\n6. Excellent problem-solving and communication skills",
  "timestamp": "2025-12-18T13:45:00Z"
}
```

---

## 📚 API Reference

### DocumentUpload Service (Port 7048)

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/api/Documents/upload` | Upload a CV or Job Description |
| GET | `/api/Documents/{id}` | Get document by ID |
| GET | `/api/Documents/{id}/metadata` | Get parsed metadata |
| PUT | `/api/Documents/{id}/metadata` | Update metadata (internal) |
| GET | `/api/Documents/{id}/content` | Download document file |
| GET | `/api/Documents` | List all documents (paginated) |
| DELETE | `/api/Documents/{id}` | Delete document |
| POST | `/api/Documents/{id}/parse` | Manually trigger parsing |

### DocumentParser Service (Port 7049)

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/api/Parsing/{id}/parse` | Parse document and extract metadata |
| POST | `/api/Parsing/{id}/chunk` | Chunk document for embeddings |
| GET | `/api/Parsing/{id}/chunks` | Get document chunks |
| GET | `/api/Parsing/{id}/status` | Get parsing status |

### EmbeddingService (Port 7050)

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/api/Embedding/generate` | Generate embeddings for document |
| POST | `/api/Embedding/generate-text` | Generate embedding for text query |

### VectorService (Port 7051)

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/api/Vector/store` | Store embeddings in Qdrant |
| POST | `/api/Vector/search` | Search similar vectors |
| DELETE | `/api/Vector/{id}` | Delete document vectors |

### QueryService (Port 7052)

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/api/Query/semantic` | Semantic search across documents |
| POST | `/api/Query/chat` | AI chat with document context |
| POST | `/api/Query/summarize` | Summarize document |
| POST | `/api/Query/compare` | Compare multiple CVs |

---

## 🔍 Complete End-to-End Example

### Upload and Search Workflow

```powershell
# Step 1: Upload multiple CVs
$cvIds = @()

# Upload CV 1
$response1 = curl -X POST http://localhost:7048/api/Documents/upload `
  -F "file=@TestData/SampleCVs/CV_Michael_Anderson_Senior_DotNet.txt" `
  -F "uploadedBy=hr@company.com" `
  -F "documentType=CV" | ConvertFrom-Json
$cvIds += $response1.id

# Upload CV 2
$response2 = curl -X POST http://localhost:7048/api/Documents/upload `
  -F "file=@TestData/SampleCVs/CV_Sarah_Johnson_Frontend_Developer.txt" `
  -F "uploadedBy=hr@company.com" `
  -F "documentType=CV" | ConvertFrom-Json
$cvIds += $response2.id

# Step 2: Wait for automatic parsing (10 seconds)
Start-Sleep -Seconds 10

# Step 3: Verify metadata is populated
foreach ($id in $cvIds) {
  $metadata = curl http://localhost:7048/api/Documents/$id/metadata | ConvertFrom-Json
  Write-Host "Candidate: $($metadata.candidateName)"
  Write-Host "Experience: $($metadata.yearsOfExperience) years"
  Write-Host "Skills: $($metadata.technicalSkills -join ', ')"
  Write-Host "---"
}

# Step 4: Process for vector search (chunk + embed + store)
foreach ($id in $cvIds) {
  # Chunk document
  curl -X POST http://localhost:7049/api/Parsing/$id/chunk
  
  # Generate embeddings
  curl -X POST http://localhost:7050/api/Embedding/generate `
    -H "Content-Type: application/json" `
    -d "{\"documentId\": \"$id\"}"
}

# Step 5: Search for candidates
curl -X POST http://localhost:7052/api/Query/semantic `
  -H "Content-Type: application/json" `
  -d '{
    "query": "Frontend developer with React and TypeScript",
    "maxResults": 10
  }'
```

---

## 🛠️ Troubleshooting

### Problem: Metadata is Empty After Upload

**Cause:** Parsing hasn't completed yet or failed

**Solution:**
```powershell
# Check if parsing was triggered
# Manually trigger parsing
curl -X POST http://localhost:7048/api/Documents/{id}/parse

# Wait 5-10 seconds
Start-Sleep -Seconds 10

# Check metadata again
curl http://localhost:7048/api/Documents/{id}/metadata
```

### Problem: Search Returns No Results

**Possible causes:**
1. Documents not embedded yet
2. Query too specific
3. Qdrant not running

**Solutions:**
```powershell
# 1. Check Qdrant is running
curl http://localhost:6333/health

# 2. Verify vectors are stored
curl http://localhost:7051/api/Vector/health

# 3. Re-process document
curl -X POST http://localhost:7049/api/Parsing/{id}/chunk
curl -X POST http://localhost:7050/api/Embedding/generate -d "{\"documentId\":\"$id\"}"

# 4. Try broader search query
curl -X POST http://localhost:7052/api/Query/semantic `
  -d '{"query": "developer", "maxResults": 20, "minScore": 0.5}'
```

### Problem: Database Schema Errors

**Solution:** Database needs to be recreated with latest schema

The system automatically drops and recreates the database on startup (see Program.cs in DocumentUpload).

If you need to manually recreate:
```powershell
# Stop all services first
# Then start DocumentUpload - it will recreate the database
dotnet run --project CVReviewSystem.DocumentUpload
```

---

## 📊 Service Health Checks

Check if all services are running:

```powershell
curl http://localhost:7048/api/Documents/health
curl http://localhost:7049/api/Parsing/health
curl http://localhost:7050/api/Embedding/health
curl http://localhost:7051/api/Vector/health
curl http://localhost:7052/api/Query/health
```

All should return:
```json
{
  "service": "ServiceName",
  "status": "Healthy",
  "timestamp": "2025-12-18T13:00:00Z"
}
```

---

## 🎯 Quick Reference Card

### Essential Endpoints

```
📤 Upload:     POST   localhost:7048/api/Documents/upload
📊 Metadata:   GET    localhost:7048/api/Documents/{id}/metadata
🔍 Search:     POST   localhost:7052/api/Query/semantic
💬 Chat:       POST   localhost:7052/api/Query/chat
🔄 Parse:      POST   localhost:7048/api/Documents/{id}/parse
```

### Service Ports

```
7048 - DocumentUpload
7049 - DocumentParser
7050 - EmbeddingService
7051 - VectorService
7052 - QueryService
7053 - AIAgent
6333 - Qdrant
```

---

## 📞 Support

For issues or questions:
1. Check logs in each service terminal
2. Verify all services are running
3. Check configuration files (appsettings.json)
4. Review this documentation

**Log Locations:**
- Console output for each service
- Application Insights (if configured)

---

**Last Updated:** December 18, 2025
**Version:** 2.0
