-- Manual migration to add DocType column to existing Documents table
-- Run this if you already have Documents table but no DocType column

-- Check if column exists, and add it if it doesn't
IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Documents]') AND name = 'DocType')
BEGIN
    ALTER TABLE Documents
    ADD DocType INT NOT NULL DEFAULT 0;
    
    PRINT 'DocType column added successfully with default value 0 (CV)';
END
ELSE
BEGIN
    PRINT 'DocType column already exists';
END
GO

-- Add index on DocType if it doesn't exist
IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_Documents_DocType' AND object_id = OBJECT_ID(N'[dbo].[Documents]'))
BEGIN
    CREATE INDEX IX_Documents_DocType ON Documents(DocType);
    PRINT 'Index IX_Documents_DocType created successfully';
END
ELSE
BEGIN
    PRINT 'Index IX_Documents_DocType already exists';
END
GO

-- Verify the changes
SELECT 
    COLUMN_NAME, 
    DATA_TYPE, 
    IS_NULLABLE, 
    COLUMN_DEFAULT
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_NAME = 'Documents' AND COLUMN_NAME = 'DocType';
