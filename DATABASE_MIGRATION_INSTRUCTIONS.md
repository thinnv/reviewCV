# Database Migration: Add DocumentType Column

## Changes Made

The system has been updated to support both **CV** and **Job Description** document types. The following changes were made:

### 1. Model Updates
- Added `DocumentType` property to `CVDocument` record (defaults to `DocumentType.CV`)
- Added `DocType` property to `CVDocumentEntity` database entity
- Added database index on `DocType` for faster filtering

### 2. API Updates  
- Upload endpoint now accepts optional `documentType` parameter (`CV` or `JobDescription`)
- VectorService now returns actual document type in search results instead of hardcoding `CV`
- QueryService enriches search results with actual document type

### 3. Database Schema Changes Required
A new column `DocType` (int, NOT NULL) needs to be added to the `Documents` table with a default value of `0` (CV).

## Migration Steps

### Option 1: Using EF Core Migrations (Recommended)

```powershell
# Navigate to DocumentUpload project
cd CVReviewSystem.DocumentUpload

# Create migration
dotnet ef migrations add AddDocumentType --context DocumentContext

# Review the generated migration file in Migrations/ folder

# Apply migration to database
dotnet ef database update --context DocumentContext
```

### Option 2: Manual SQL Script

If you prefer to apply the migration manually, use this SQL script:

```sql
-- Add DocType column with default value
ALTER TABLE Documents
ADD DocType INT NOT NULL DEFAULT 0;

-- Add index for faster filtering by document type
CREATE INDEX IX_Documents_DocType ON Documents(DocType);

-- Optional: Update existing records if needed
-- UPDATE Documents SET DocType = 0 WHERE DocType IS NULL; -- Not needed with DEFAULT
```

### Option 3: Drop and Recreate Database (Development Only)

**⚠️ WARNING: This will delete all existing data!**

```powershell
# Drop the database
dotnet ef database drop --context DocumentContext --force

# Recreate with new schema
dotnet ef database update --context DocumentContext
```

## DocumentType Enum Values

```csharp
public enum DocumentType
{
    CV = 0,           // Default: Curriculum Vitae / Resume
    JobDescription = 1 // Job posting / Job description
}
```

## API Usage Examples

### Upload a CV (default behavior)
```bash
curl -X POST http://localhost:7048/api/Documents/upload \
  -F "file=@resume.pdf" \
  -F "uploadedBy=john.doe@example.com"
```

### Upload a CV (explicit)
```bash
curl -X POST http://localhost:7048/api/Documents/upload \
  -F "file=@resume.pdf" \
  -F "uploadedBy=john.doe@example.com" \
  -F "documentType=CV"
```

### Upload a Job Description
```bash
curl -X POST http://localhost:7048/api/Documents/upload \
  -F "file=@job_description.pdf" \
  -F "uploadedBy=hr@company.com" \
  -F "documentType=JobDescription"
```

## Testing the Migration

After applying the migration, verify:

1. **Check database schema:**
   ```sql
   -- SQL Server
   SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, COLUMN_DEFAULT
   FROM INFORMATION_SCHEMA.COLUMNS
   WHERE TABLE_NAME = 'Documents' AND COLUMN_NAME = 'DocType';
   
   -- Should show: DocType, int, NO, ((0))
   ```

2. **Upload test documents:**
   ```powershell
   # Upload a CV
   curl -X POST http://localhost:7048/api/Documents/upload \
     -F "file=@TestData/SampleCVs/CV_Michael_Anderson_Senior_DotNet.txt" \
     -F "uploadedBy=test@test.com" \
     -F "documentType=CV"
   
   # Upload a Job Description
   curl -X POST http://localhost:7048/api/Documents/upload \
     -F "file=@TestData/JobDescriptions/Senior_DotNet_Developer.txt" \
     -F "uploadedBy=test@test.com" \
     -F "documentType=JobDescription"
   ```

3. **Verify document types in search results:**
   ```powershell
   # Search for documents
   curl -X POST http://localhost:7xxx/api/Query/semantic \
     -H "Content-Type: application/json" \
     -d '{
       "query": "Senior .NET Developer",
       "maxResults": 10
     }'
   
   # Check that results include "docType": "CV" or "docType": "JobDescription"
   ```

## Rollback Instructions

If you need to rollback this migration:

### Using EF Core:
```powershell
# List migrations
dotnet ef migrations list --context DocumentContext

# Rollback to previous migration
dotnet ef database update <PreviousMigrationName> --context DocumentContext

# Remove the migration file
dotnet ef migrations remove --context DocumentContext
```

### Manual SQL:
```sql
-- Remove index
DROP INDEX IX_Documents_DocType ON Documents;

-- Remove column
ALTER TABLE Documents DROP COLUMN DocType;
```

## Compatibility Notes

- Existing API calls without `documentType` parameter will default to `CV`
- All existing documents will have `DocType = 0` (CV)
- MCP tools and old code will continue to work with default values
- Search results now include actual document type instead of hardcoded `CV`

## Next Steps

After migration:
1. ✅ Test upload with both CV and JobDescription types
2. ✅ Verify vector search returns correct document types
3. ✅ Update any client applications to send `documentType` parameter
4. ✅ Consider adding filtering by document type in search endpoints
5. ✅ Update documentation and API examples
