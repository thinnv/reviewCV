using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using CVReviewSystem.Shared.Models;

namespace CVReviewSystem.DocumentUpload.Data;

public static class JsonHelpers
{
    public static string SerializeDict(Dictionary<string, object> dict)
    {
        return JsonSerializer.Serialize(dict, JsonSerializerOptions.Default);
    }
    
    public static Dictionary<string, object> DeserializeDict(string json)
    {
        return !string.IsNullOrEmpty(json) 
            ? JsonSerializer.Deserialize<Dictionary<string, object>>(json, JsonSerializerOptions.Default) ?? new()
            : new();
    }
}

public class DocumentContext : DbContext
{
    public DocumentContext(DbContextOptions<DocumentContext> options) : base(options)
    {
    }

    public DbSet<CVDocumentEntity> Documents { get; set; }
    public DbSet<CVMetadataEntity> Metadata { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CVDocumentEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.FileName).IsRequired().HasMaxLength(255);
            entity.Property(e => e.ContentType).IsRequired().HasMaxLength(100);
            entity.Property(e => e.UploadedBy).IsRequired().HasMaxLength(100);
            entity.Property(e => e.BlobPath).HasMaxLength(500);
            entity.HasIndex(e => e.UploadedAt);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.DocType);
        });

        modelBuilder.Entity<CVMetadataEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne<CVDocumentEntity>()
                .WithOne(d => d.Metadata)
                .HasForeignKey<CVMetadataEntity>(e => e.DocumentId);
            entity.Property(e => e.CandidateName).HasMaxLength(200);
            entity.Property(e => e.Email).HasMaxLength(100);
            entity.Property(e => e.Phone).HasMaxLength(50);
            entity.Property(e => e.Summary).HasMaxLength(2000);
            entity.Property(e => e.Skills).HasConversion(
                v => string.Join(';', v),
                v => (v ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries).ToList());
            entity.Property(e => e.TechnicalSkills).HasConversion(
                v => string.Join(';', v),
                v => (v ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries).ToList());
            entity.Property(e => e.SoftSkills).HasConversion(
                v => string.Join(';', v),
                v => (v ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries).ToList());
            entity.Property(e => e.Certifications).HasConversion(
                v => string.Join(';', v),
                v => (v ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries).ToList());
            entity.Property(e => e.WorkHistory).HasConversion(
                v => JsonSerializer.Serialize<List<WorkExperience>>(v, (JsonSerializerOptions)null),
                v => JsonSerializer.Deserialize<List<WorkExperience>>(v, (JsonSerializerOptions)null) ?? new List<WorkExperience>());
            entity.Property(e => e.EducationHistory).HasConversion(
                v => JsonSerializer.Serialize<List<Education>>(v, (JsonSerializerOptions)null),
                v => JsonSerializer.Deserialize<List<Education>>(v, (JsonSerializerOptions)null) ?? new List<Education>());
            entity.Property(e => e.CustomFields).HasConversion(
                v => JsonHelpers.SerializeDict(v),
                v => JsonHelpers.DeserializeDict(v));
        });
    }
}

public class CVDocumentEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastModified { get; set; } = DateTime.UtcNow;
    public string UploadedBy { get; set; } = string.Empty;
    public DocumentStatus Status { get; set; } = DocumentStatus.Uploaded;    public DocumentType DocType { get; set; } = DocumentType.CV;    public string? BlobPath { get; set; }
    
    // Navigation property
    public CVMetadataEntity? Metadata { get; set; }
}

public class CVMetadataEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public string? CandidateName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public int? YearsOfExperience { get; set; }
    public List<string> Skills { get; set; } = new();
    public List<string> TechnicalSkills { get; set; } = new();
    public List<string> SoftSkills { get; set; } = new();
    public List<WorkExperience> WorkHistory { get; set; } = new();
    public List<Education> EducationHistory { get; set; } = new();
    public List<string> Certifications { get; set; } = new();
    public string? Summary { get; set; }
    public Dictionary<string, object> CustomFields { get; set; } = new();
}