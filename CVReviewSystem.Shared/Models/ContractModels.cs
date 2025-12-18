namespace CVReviewSystem.Shared.Models;

// CV Document
public record CVDocument(
    Guid Id,
    string FileName,
    string ContentType,
    long FileSize,
    DateTime UploadedAt,
    DateTime LastModified,
    string UploadedBy,
    DocumentStatus Status,
    DocumentType DocType = DocumentType.CV,
    string? BlobPath = null,
    CVMetadata? Metadata = null
)
{
    public long FileSizeBytes => FileSize;
};

public record CVMetadata(
    string? CandidateName,
    string? Email,
    string? Phone,
    int? YearsOfExperience,
    List<string> Skills,
    List<string> TechnicalSkills,
    List<string> SoftSkills,
    List<WorkExperience> WorkHistory,
    List<Education> EducationHistory,
    List<string> Certifications,
    string? Summary,
    Dictionary<string, object> CustomFields
);

public record WorkExperience(
    string Company,
    string Position,
    DateTime? StartDate,
    DateTime? EndDate,
    string? Description,
    List<string> Achievements
);

public record Education(
    string Institution,
    string Degree,
    string? FieldOfStudy,
    DateTime? GraduationDate,
    string? GPA
);

// Job Description Document
public record JobDescriptionDocument(
    Guid Id,
    string FileName,
    string ContentType,
    long FileSize,
    DateTime UploadedAt,
    DateTime LastModified,
    string UploadedBy,
    DocumentStatus Status,
    string? BlobPath = null,
    JobDescriptionMetadata? Metadata = null
)
{
    public long FileSizeBytes => FileSize;
};

public record JobDescriptionMetadata(
    string? JobTitle,
    string? Company,
    string? Department,
    string? Location,
    string? EmploymentType,
    int? MinYearsExperience,
    int? MaxYearsExperience,
    List<string> RequiredSkills,
    List<string> PreferredSkills,
    List<string> RequiredEducation,
    string? Description,
    decimal? MinSalary,
    decimal? MaxSalary,
    string? Currency,
    Dictionary<string, object> CustomFields
);

// Base document type for unified handling
public record Document(
    Guid Id,
    string FileName,
    string ContentType,
    long FileSize,
    DateTime UploadedAt,
    DateTime LastModified,
    string UploadedBy,
    DocumentStatus Status,
    DocumentType DocType,
    string? BlobPath = null
)
{
    public long FileSizeBytes => FileSize;
};

public enum DocumentType
{
    CV,
    JobDescription
}

public enum DocumentStatus
{
    Uploaded,
    Parsing,
    Parsed,
    EmbeddingGeneration,
    EmbeddingComplete,
    ProcessingComplete,
    Failed
}

public record DocumentChunk(
    Guid Id,
    Guid DocumentId,
    string Content,
    int ChunkIndex,
    int StartPosition,
    int EndPosition,
    ChunkType Type,
    Dictionary<string, object> Metadata
);

public enum ChunkType
{
    Header,
    Section,
    Experience,
    Education,
    Skills,
    Summary,
    Requirements,
    Other
}

public record VectorEmbedding(
    Guid Id,
    Guid ChunkId,
    float[] Vector,
    string Model,
    DateTime CreatedAt,
    Guid? DocumentId = null  // Added optional DocumentId for better tracking
);

// CV Matching Requests
public record CVMatchRequest(
    Guid JobDescriptionId,
    int MaxResults = 20,
    float MinScore = 0.6f,
    CVMatchFilters? Filters = null
);

public record CVMatchFilters(
    int? MinYearsExperience,
    int? MaxYearsExperience,
    List<string>? RequiredSkills,
    List<string>? PreferredSkills,
    List<string>? RequiredEducation,
    string? Location
);

public record CVMatchResult(
    Guid CVId,
    Guid JobDescriptionId,
    string CandidateName,
    float OverallScore,
    float SkillsMatchScore,
    float ExperienceMatchScore,
    float EducationMatchScore,
    List<string> MatchedSkills,
    List<string> MissingSkills,
    string? MatchSummary,
    CVMetadata CVMetadata,
    Dictionary<string, object> Details
);

public record SearchRequest(
    string Query,
    int MaxResults = 10,
    float MinScore = 0.7f,
    DocumentType? DocumentType = null,
    Dictionary<string, object>? Filters = null
);

public record SearchResult(
    Guid DocumentId,
    Guid ChunkId,
    string Content,
    float Score,
    DocumentType DocType,
    Dictionary<string, object> Metadata,
    Dictionary<string, object> Highlights
);

public record SummarizationRequest(
    List<Guid> DocumentIds,
    SummaryType Type,
    int MaxLength = 500,
    string? Focus = null
);

public enum SummaryType
{
    Overview,
    KeyTerms,
    SkillsAssessment,
    Comparison,
    MatchAnalysis
}

public record SummarizationResult(
    string Summary,
    List<string> KeyPoints,
    Dictionary<string, object> Insights,
    DateTime GeneratedAt
);

public record ProcessingStatus(
    Guid RequestId,
    string Stage,
    float Progress,
    string? Message = null,
    DateTime LastUpdated = default
);

// New request model for storing embeddings with document mapping
public record StoreEmbeddingsRequest(
    VectorEmbedding[] Embeddings,
    Dictionary<Guid, Guid>? ChunkToDocumentMap = null,  // Maps ChunkId to DocumentId
    Dictionary<Guid, string>? ChunkContentMap = null     // Maps ChunkId to Content
);