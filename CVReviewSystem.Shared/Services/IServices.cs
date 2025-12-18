using CVReviewSystem.Shared.Models;

namespace CVReviewSystem.Shared.Services;

public interface IDocumentUploadService
{
    Task<CVDocument> UploadDocumentAsync(
        string fileName, 
        Stream content, 
        string contentType, 
        string uploadedBy,
        DocumentType docType = DocumentType.CV);
    
    // Overload for MCP server with byte array
    Task<CVDocument> UploadDocumentAsync(
        string fileName, 
        string contentType, 
        byte[] content, 
        string uploadedBy,
        DocumentType docType = DocumentType.CV);
    
    Task<CVDocument?> GetDocumentAsync(Guid documentId);
    Task<CVMetadata?> GetDocumentMetadataAsync(Guid documentId);
    Task<IEnumerable<CVDocument>> GetDocumentsAsync(
        int page = 1, 
        int pageSize = 20);
    
    // Extended methods for MCP server
    Task<IEnumerable<CVDocument>> GetDocumentsAsync(
        string? uploadedBy = null, 
        string? status = null, 
        int limit = 50, 
        int offset = 0);
    
    Task<bool> DeleteDocumentAsync(Guid documentId);
    
    Task<bool> UpdateDocumentMetadataAsync(
        Guid documentId, 
        string? title = null, 
        List<string>? tags = null, 
        string? notes = null);
    
    Task<byte[]> GetDocumentContentAsync(Guid documentId);
    
    Task<object> GetUploadStatisticsAsync(string period = "month", string groupBy = "status");
    
    // New method for parsing service integration
    Task<bool> CreateOrUpdateMetadataFromParsingAsync(
        Guid documentId,
        CVMetadata parsedMetadata);
    
    // Utility method to ensure all documents have metadata
    Task<int> EnsureAllDocumentsHaveMetadataAsync();
    
    // Utility method to ensure blob storage is initialized
    Task<bool> EnsureBlobStorageInitializedAsync();
}

public interface IDocumentParsingService
{
    Task<CVMetadata> ParseDocumentAsync(Guid documentId);
    Task<List<DocumentChunk>> ChunkDocumentAsync(Guid documentId);
    Task<ProcessingStatus> GetParsingStatusAsync(Guid documentId);
    Task<bool> SaveMetadataAsync(Guid documentId, CVMetadata metadata);
}

public interface IEmbeddingService
{
    Task<VectorEmbedding[]> GenerateEmbeddingsAsync(List<DocumentChunk> chunks);
    Task<VectorEmbedding> GenerateEmbeddingAsync(string text);
    Task<ProcessingStatus> GetEmbeddingStatusAsync(Guid documentId);
}

public interface IVectorService
{
    Task StoreEmbeddingsAsync(VectorEmbedding[] embeddings);
    Task<SearchResult[]> SearchSimilarAsync(
        float[] queryVector, 
        int maxResults = 10, 
        float minScore = 0.7f,
        Dictionary<string, object>? filters = null);  // ?? ADD FILTERS PARAMETER
    
    Task<SearchResult[]> SearchAsync(SearchRequest request);
    Task<bool> DeleteDocumentEmbeddingsAsync(Guid documentId);
}

public interface IQueryService
{
    Task<SearchResult[]> SemanticSearchAsync(SearchRequest request);
    Task<SummarizationResult> SummarizeAsync(SummarizationRequest request);
    Task<SearchResult[]> HybridSearchAsync(
        string query, 
        Dictionary<string, object>? filters = null);
}

public interface IAIAgentService
{
    Task<ProcessingStatus> ProcessDocumentAsync(Guid documentId);
    Task<string> ChatAsync(string message, Guid? contextDocumentId = null);
    Task<SummarizationResult> AnalyzeContractAsync(Guid documentId);
    Task<string> CompareContractsAsync(List<Guid> documentIds);
}

public interface IWorkflowService
{
    Task<Guid> StartWorkflowAsync(string workflowName, object parameters);
    Task<ProcessingStatus> GetWorkflowStatusAsync(Guid workflowId);
    Task<bool> CancelWorkflowAsync(Guid workflowId);
    Task UpdateWorkflowStatusAsync(Guid workflowId, string stage, float progress, string? message = null);
}