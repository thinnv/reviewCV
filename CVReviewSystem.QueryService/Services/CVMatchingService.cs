using System.Text.Json;

namespace CVReviewSystem.QueryService.Services;

public class CVMatchingService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<CVMatchingService> _logger;
    private readonly IConfiguration _configuration;

    public CVMatchingService(
        IHttpClientFactory httpClientFactory,
        ILogger<CVMatchingService> logger,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task<List<CVMatchResult>> FindMatchingCVsAsync(CVMatchRequest request)
    {
        try
        {
            _logger.LogInformation("Finding CVs matching Job Description {JobDescriptionId}", request.JobDescriptionId);

            // Step 1: Get the Job Description details
            var jobDescription = await GetJobDescriptionAsync(request.JobDescriptionId);
            
            // Step 2: Generate embedding for the job description
            var jdEmbedding = await GenerateJDEmbeddingAsync(jobDescription);
            
            // Step 3: Search for similar CV embeddings in vector database
            var vectorResults = await SearchCVsByEmbeddingAsync(jdEmbedding, request.MaxResults);
            
            // Step 4: For each CV, calculate match scores
            var matchResults = new List<CVMatchResult>();
            foreach (var result in vectorResults)
            {
                var cvMetadata = await GetCVMetadataAsync(result.DocumentId);
                var matchScore = CalculateMatchScore(cvMetadata, jobDescription, result.Score);
                matchResults.Add(matchScore);
            }
            
            // Step 5: Apply filters
            matchResults = ApplyFilters(matchResults, request.Filters);
            
            // Step 6: Sort by overall score and apply min score filter
            matchResults = matchResults
                .Where(r => r.OverallScore >= request.MinScore)
                .OrderByDescending(r => r.OverallScore)
                .Take(request.MaxResults)
                .ToList();

            _logger.LogInformation("Found {Count} matching CVs for Job Description {JobDescriptionId}", 
                matchResults.Count, request.JobDescriptionId);

            return matchResults;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to find matching CVs for Job Description {JobDescriptionId}", 
                request.JobDescriptionId);
            throw;
        }
    }

    private async Task<JobDescriptionMetadata> GetJobDescriptionAsync(Guid jobDescriptionId)
    {
        // Call DocumentUpload service to get JD metadata
        var client = _httpClientFactory.CreateClient();
        var documentUploadUrl = _configuration["Services:DocumentUpload"] ?? "http://localhost:5001";
        
        var response = await client.GetAsync($"{documentUploadUrl}/api/documents/{jobDescriptionId}/metadata");
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        var metadata = JsonSerializer.Deserialize<JobDescriptionMetadata>(content, new JsonSerializerOptions 
        { 
            PropertyNameCaseInsensitive = true 
        });
        
        return metadata ?? throw new Exception($"Job Description {jobDescriptionId} not found");
    }

    private async Task<CVMetadata> GetCVMetadataAsync(Guid cvId)
    {
        // Call DocumentUpload service to get CV metadata
        var client = _httpClientFactory.CreateClient();
        var documentUploadUrl = _configuration["Services:DocumentUpload"] ?? "http://localhost:5001";
        
        var response = await client.GetAsync($"{documentUploadUrl}/api/documents/{cvId}/metadata");
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        var metadata = JsonSerializer.Deserialize<CVMetadata>(content, new JsonSerializerOptions 
        { 
            PropertyNameCaseInsensitive = true 
        });
        
        return metadata ?? throw new Exception($"CV {cvId} not found");
    }

    private async Task<float[]> GenerateJDEmbeddingAsync(JobDescriptionMetadata jobDescription)
    {
        // Create a comprehensive text representation of the JD for embedding
        var jdText = $"{jobDescription.JobTitle} {jobDescription.Description} " +
                     $"Required Skills: {string.Join(", ", jobDescription.RequiredSkills)} " +
                     $"Preferred Skills: {string.Join(", ", jobDescription.PreferredSkills)} " +
                     $"Experience: {jobDescription.MinYearsExperience}-{jobDescription.MaxYearsExperience} years " +
                     $"Education: {string.Join(", ", jobDescription.RequiredEducation)}";

        // Call Embedding service
        var client = _httpClientFactory.CreateClient();
        var embeddingServiceUrl = _configuration["Services:EmbeddingService"] ?? "http://localhost:5003";
        
        var requestContent = new StringContent(
            JsonSerializer.Serialize(new { text = jdText }),
            System.Text.Encoding.UTF8,
            "application/json");

        var response = await client.PostAsync($"{embeddingServiceUrl}/api/embeddings/generate", requestContent);
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<EmbeddingResponse>(content, new JsonSerializerOptions 
        { 
            PropertyNameCaseInsensitive = true 
        });
        
        return result?.Embedding ?? throw new Exception("Failed to generate JD embedding");
    }

    private async Task<List<VectorSearchResult>> SearchCVsByEmbeddingAsync(float[] embedding, int maxResults)
    {
        // Call Vector service to search for similar CVs
        var client = _httpClientFactory.CreateClient();
        var vectorServiceUrl = _configuration["Services:VectorService"] ?? "http://localhost:5004";
        
        var searchRequest = new
        {
            embedding = embedding,
            maxResults = maxResults * 2, // Get more results initially for filtering
            documentType = "CV"
        };

        var requestContent = new StringContent(
            JsonSerializer.Serialize(searchRequest),
            System.Text.Encoding.UTF8,
            "application/json");

        var response = await client.PostAsync($"{vectorServiceUrl}/api/vector/search", requestContent);
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        var results = JsonSerializer.Deserialize<List<VectorSearchResult>>(content, new JsonSerializerOptions 
        { 
            PropertyNameCaseInsensitive = true 
        });
        
        return results ?? new List<VectorSearchResult>();
    }

    private CVMatchResult CalculateMatchScore(CVMetadata cv, JobDescriptionMetadata jd, float semanticScore)
    {
        // Calculate skills match
        var requiredSkillsMatch = jd.RequiredSkills
            .Count(reqSkill => cv.Skills.Any(cvSkill => 
                cvSkill.Equals(reqSkill, StringComparison.OrdinalIgnoreCase)));
        
        var preferredSkillsMatch = jd.PreferredSkills
            .Count(prefSkill => cv.Skills.Any(cvSkill => 
                cvSkill.Equals(prefSkill, StringComparison.OrdinalIgnoreCase)));
        
        var totalRequiredSkills = jd.RequiredSkills.Count;
        var skillsMatchScore = totalRequiredSkills > 0 
            ? (float)requiredSkillsMatch / totalRequiredSkills 
            : 0f;
        
        // Add bonus for preferred skills
        if (jd.PreferredSkills.Count > 0)
        {
            var preferredBonus = (float)preferredSkillsMatch / jd.PreferredSkills.Count * 0.2f;
            skillsMatchScore = Math.Min(1.0f, skillsMatchScore + preferredBonus);
        }

        // Calculate experience match
        var experienceMatchScore = 1.0f;
        if (cv.YearsOfExperience.HasValue && jd.MinYearsExperience.HasValue)
        {
            if (cv.YearsOfExperience.Value >= jd.MinYearsExperience.Value)
            {
                if (jd.MaxYearsExperience.HasValue && cv.YearsOfExperience.Value > jd.MaxYearsExperience.Value)
                {
                    // Overqualified - slight penalty
                    experienceMatchScore = 0.9f;
                }
                else
                {
                    experienceMatchScore = 1.0f;
                }
            }
            else
            {
                // Under minimum - proportional score
                var ratio = (float)cv.YearsOfExperience.Value / jd.MinYearsExperience.Value;
                experienceMatchScore = Math.Max(0.3f, ratio);
            }
        }

        // Calculate education match (simple check if requirements are met)
        var educationMatchScore = 0.8f; // Default moderate score if no specific requirements
        if (jd.RequiredEducation.Count > 0 && cv.EducationHistory.Count > 0)
        {
            var hasMatchingEducation = jd.RequiredEducation.Any(reqEdu =>
                cv.EducationHistory.Any(cvEdu => 
                    cvEdu.Degree.Contains(reqEdu, StringComparison.OrdinalIgnoreCase) ||
                    (cvEdu.FieldOfStudy != null && reqEdu.Contains(cvEdu.FieldOfStudy, StringComparison.OrdinalIgnoreCase))));
            
            educationMatchScore = hasMatchingEducation ? 1.0f : 0.5f;
        }

        // Calculate overall score (weighted average)
        var overallScore = (semanticScore * 0.3f) +      // 30% semantic similarity
                          (skillsMatchScore * 0.40f) +    // 40% skills match
                          (experienceMatchScore * 0.20f) + // 20% experience match
                          (educationMatchScore * 0.10f);   // 10% education match

        // Identify matched and missing skills
        var matchedSkills = cv.Skills
            .Where(cvSkill => jd.RequiredSkills.Any(reqSkill => 
                reqSkill.Equals(cvSkill, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        
        var missingSkills = jd.RequiredSkills
            .Where(reqSkill => !cv.Skills.Any(cvSkill => 
                cvSkill.Equals(reqSkill, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        // Generate match summary
        var matchSummary = GenerateMatchSummary(cv, jd, skillsMatchScore, experienceMatchScore, educationMatchScore);

        return new CVMatchResult(
            Guid.NewGuid(), // CV ID would come from the actual CV document
            jd.CustomFields.ContainsKey("Id") ? (Guid)jd.CustomFields["Id"] : Guid.Empty,
            cv.CandidateName ?? "Unknown",
            overallScore,
            skillsMatchScore,
            experienceMatchScore,
            educationMatchScore,
            matchedSkills,
            missingSkills,
            matchSummary,
            cv,
            new Dictionary<string, object>
            {
                ["SemanticScore"] = semanticScore,
                ["RequiredSkillsMatched"] = requiredSkillsMatch,
                ["TotalRequiredSkills"] = totalRequiredSkills,
                ["PreferredSkillsMatched"] = preferredSkillsMatch
            }
        );
    }

    private string GenerateMatchSummary(CVMetadata cv, JobDescriptionMetadata jd, 
        float skillsScore, float experienceScore, float educationScore)
    {
        var summary = new List<string>();

        // Skills assessment
        if (skillsScore >= 0.8f)
            summary.Add("Strong skills match");
        else if (skillsScore >= 0.6f)
            summary.Add("Good skills match with some gaps");
        else
            summary.Add("Skills require development");

        // Experience assessment
        if (cv.YearsOfExperience.HasValue && jd.MinYearsExperience.HasValue)
        {
            if (experienceScore >= 0.9f)
                summary.Add($"{cv.YearsOfExperience} years experience meets requirements");
            else if (cv.YearsOfExperience < jd.MinYearsExperience)
                summary.Add($"Under minimum experience requirement");
        }

        // Education assessment
        if (educationScore >= 0.9f)
            summary.Add("Education requirements met");

        return string.Join(". ", summary) + ".";
    }

    private List<CVMatchResult> ApplyFilters(List<CVMatchResult> results, CVMatchFilters? filters)
    {
        if (filters == null)
            return results;

        var filtered = results.AsEnumerable();

        if (filters.MinYearsExperience.HasValue)
        {
            filtered = filtered.Where(r => 
                r.CVMetadata.YearsOfExperience.HasValue && 
                r.CVMetadata.YearsOfExperience.Value >= filters.MinYearsExperience.Value);
        }

        if (filters.MaxYearsExperience.HasValue)
        {
            filtered = filtered.Where(r => 
                r.CVMetadata.YearsOfExperience.HasValue && 
                r.CVMetadata.YearsOfExperience.Value <= filters.MaxYearsExperience.Value);
        }

        if (filters.RequiredSkills != null && filters.RequiredSkills.Count > 0)
        {
            filtered = filtered.Where(r => 
                filters.RequiredSkills.All(reqSkill => 
                    r.CVMetadata.Skills.Any(cvSkill => 
                        cvSkill.Equals(reqSkill, StringComparison.OrdinalIgnoreCase))));
        }

        return filtered.ToList();
    }

    // Helper classes for deserialization
    private class EmbeddingResponse
    {
        public float[] Embedding { get; set; } = Array.Empty<float>();
    }

    private class VectorSearchResult
    {
        public Guid DocumentId { get; set; }
        public float Score { get; set; }
    }
}
