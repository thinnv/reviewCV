using System.Text.Json;

namespace CVReviewSystem.AIAgent.Services;

public class CVAnalysisService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<CVAnalysisService> _logger;
    private readonly IConfiguration _configuration;

    public CVAnalysisService(
        IHttpClientFactory httpClientFactory,
        ILogger<CVAnalysisService> logger,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task<CVAnalysisResult> AnalyzeCVForJobAsync(Guid cvId, Guid jobDescriptionId)
    {
        try
        {
            _logger.LogInformation("Analyzing CV {CVId} for Job Description {JobId}", cvId, jobDescriptionId);

            // Get CV and JD metadata
            var cv = await GetCVMetadataAsync(cvId);
            var jd = await GetJobDescriptionMetadataAsync(jobDescriptionId);

            // Perform detailed analysis
            var analysis = new CVAnalysisResult
            {
                CVId = cvId,
                JobDescriptionId = jobDescriptionId,
                CandidateName = cv.CandidateName ?? "Unknown",
                JobTitle = jd.JobTitle ?? "Unknown",
                AnalysisDate = DateTime.UtcNow,
                OverallRecommendation = GenerateRecommendation(cv, jd),
                StrengthsAnalysis = AnalyzeStrengths(cv, jd),
                WeaknessesAnalysis = AnalyzeWeaknesses(cv, jd),
                SkillsGapAnalysis = AnalyzeSkillsGap(cv, jd),
                ExperienceAnalysis = AnalyzeExperience(cv, jd),
                InterviewFocusAreas = GenerateInterviewFocusAreas(cv, jd),
                CompensationInsights = GenerateCompensationInsights(cv, jd),
                NextSteps = GenerateNextSteps(cv, jd)
            };

            _logger.LogInformation("CV analysis completed for {CandidateName}", cv.CandidateName);
            return analysis;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to analyze CV {CVId} for Job {JobId}", cvId, jobDescriptionId);
            throw;
        }
    }

    public async Task<BatchAnalysisResult> AnalyzeBatchCVsAsync(List<Guid> cvIds, Guid jobDescriptionId)
    {
        var results = new List<CVAnalysisResult>();
        
        foreach (var cvId in cvIds)
        {
            try
            {
                var result = await AnalyzeCVForJobAsync(cvId, jobDescriptionId);
                results.Add(result);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to analyze CV {CVId}", cvId);
            }
        }

        var topCandidates = results
            .OrderByDescending(r => CalculateOverallScore(r))
            .Take(10)
            .ToList();

        return new BatchAnalysisResult
        {
            JobDescriptionId = jobDescriptionId,
            TotalCVsAnalyzed = cvIds.Count,
            SuccessfulAnalyses = results.Count,
            TopCandidates = topCandidates,
            SummaryInsights = GenerateBatchSummary(results),
            AnalysisDate = DateTime.UtcNow
        };
    }

    private async Task<CVMetadata> GetCVMetadataAsync(Guid cvId)
    {
        var client = _httpClientFactory.CreateClient();
        var documentUploadUrl = _configuration["Services:DocumentUpload"] ?? "http://localhost:5001";
        
        var response = await client.GetAsync($"{documentUploadUrl}/api/documents/{cvId}/metadata");
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<CVMetadata>(content, new JsonSerializerOptions 
        { 
            PropertyNameCaseInsensitive = true 
        }) ?? throw new Exception($"CV {cvId} not found");
    }

    private async Task<JobDescriptionMetadata> GetJobDescriptionMetadataAsync(Guid jdId)
    {
        var client = _httpClientFactory.CreateClient();
        var documentUploadUrl = _configuration["Services:DocumentUpload"] ?? "http://localhost:5001";
        
        var response = await client.GetAsync($"{documentUploadUrl}/api/documents/{jdId}/metadata");
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<JobDescriptionMetadata>(content, new JsonSerializerOptions 
        { 
            PropertyNameCaseInsensitive = true 
        }) ?? throw new Exception($"Job Description {jdId} not found");
    }

    private string GenerateRecommendation(CVMetadata cv, JobDescriptionMetadata jd)
    {
        var matchedSkills = cv.Skills.Intersect(jd.RequiredSkills, StringComparer.OrdinalIgnoreCase).Count();
        var totalRequired = jd.RequiredSkills.Count;
        var skillMatchRate = totalRequired > 0 ? (double)matchedSkills / totalRequired : 0;

        var experienceMatch = cv.YearsOfExperience.HasValue && jd.MinYearsExperience.HasValue
            ? cv.YearsOfExperience.Value >= jd.MinYearsExperience.Value
            : true;

        if (skillMatchRate >= 0.8 && experienceMatch)
            return "STRONG CANDIDATE - Highly recommended for immediate interview. Meets or exceeds all key requirements.";
        else if (skillMatchRate >= 0.6 && experienceMatch)
            return "GOOD CANDIDATE - Recommended for interview. Some skill gaps but overall solid match.";
        else if (skillMatchRate >= 0.4 || experienceMatch)
            return "POTENTIAL CANDIDATE - Consider for interview with focus on skill development. May require training.";
        else
            return "WEAK MATCH - Not recommended unless candidate pool is limited. Significant gaps in requirements.";
    }

    private List<string> AnalyzeStrengths(CVMetadata cv, JobDescriptionMetadata jd)
    {
        var strengths = new List<string>();

        var matchedSkills = cv.Skills.Intersect(jd.RequiredSkills, StringComparer.OrdinalIgnoreCase).ToList();
        if (matchedSkills.Count > 0)
            strengths.Add($"Has {matchedSkills.Count} required skills: {string.Join(", ", matchedSkills.Take(5))}");

        if (cv.YearsOfExperience.HasValue && jd.MinYearsExperience.HasValue && 
            cv.YearsOfExperience.Value > jd.MinYearsExperience.Value)
            strengths.Add($"Exceeds minimum experience requirement ({cv.YearsOfExperience} years vs {jd.MinYearsExperience} required)");

        if (cv.Certifications.Count > 0)
            strengths.Add($"Has relevant certifications: {string.Join(", ", cv.Certifications.Take(3))}");

        if (cv.EducationHistory.Count > 0)
            strengths.Add($"Education: {cv.EducationHistory[0].Degree} from {cv.EducationHistory[0].Institution}");

        if (strengths.Count == 0)
            strengths.Add("Review detailed profile for potential hidden strengths");

        return strengths;
    }

    private List<string> AnalyzeWeaknesses(CVMetadata cv, JobDescriptionMetadata jd)
    {
        var weaknesses = new List<string>();

        var missingSkills = jd.RequiredSkills.Except(cv.Skills, StringComparer.OrdinalIgnoreCase).ToList();
        if (missingSkills.Count > 0)
            weaknesses.Add($"Missing {missingSkills.Count} required skills: {string.Join(", ", missingSkills.Take(5))}");

        if (cv.YearsOfExperience.HasValue && jd.MinYearsExperience.HasValue && 
            cv.YearsOfExperience.Value < jd.MinYearsExperience.Value)
            weaknesses.Add($"Below minimum experience ({cv.YearsOfExperience} years vs {jd.MinYearsExperience} required)");

        if (jd.RequiredEducation.Count > 0 && cv.EducationHistory.Count == 0)
            weaknesses.Add("Education requirements not clearly met");

        if (weaknesses.Count == 0)
            weaknesses.Add("No significant weaknesses identified");

        return weaknesses;
    }

    private SkillsGapAnalysis AnalyzeSkillsGap(CVMetadata cv, JobDescriptionMetadata jd)
    {
        var matched = cv.Skills.Intersect(jd.RequiredSkills, StringComparer.OrdinalIgnoreCase).ToList();
        var missing = jd.RequiredSkills.Except(cv.Skills, StringComparer.OrdinalIgnoreCase).ToList();
        var additional = cv.Skills.Except(jd.RequiredSkills, StringComparer.OrdinalIgnoreCase).ToList();

        return new SkillsGapAnalysis
        {
            MatchedRequiredSkills = matched,
            MissingRequiredSkills = missing,
            AdditionalSkills = additional,
            MatchRate = jd.RequiredSkills.Count > 0 ? (double)matched.Count / jd.RequiredSkills.Count : 0,
            TrainingRecommendations = GenerateTrainingRecommendations(missing)
        };
    }

    private string AnalyzeExperience(CVMetadata cv, JobDescriptionMetadata jd)
    {
        if (!cv.YearsOfExperience.HasValue)
            return "Experience level not clearly specified in CV";

        if (!jd.MinYearsExperience.HasValue)
            return $"Candidate has {cv.YearsOfExperience} years of experience";

        var diff = cv.YearsOfExperience.Value - jd.MinYearsExperience.Value;
        
        if (diff >= 3)
            return $"Significantly exceeds requirements (+{diff} years). May be overqualified.";
        else if (diff >= 0)
            return $"Meets experience requirements ({cv.YearsOfExperience} years)";
        else if (diff >= -2)
            return $"Slightly below requirements ({Math.Abs(diff)} years short). Potential with right motivation.";
        else
            return $"Below minimum experience ({Math.Abs(diff)} years short). Consider only if exceptional skills.";
    }

    private List<string> GenerateInterviewFocusAreas(CVMetadata cv, JobDescriptionMetadata jd)
    {
        var focusAreas = new List<string>();

        var missingSkills = jd.RequiredSkills.Except(cv.Skills, StringComparer.OrdinalIgnoreCase).ToList();
        if (missingSkills.Count > 0)
            focusAreas.Add($"Verify ability to learn: {string.Join(", ", missingSkills.Take(3))}");

        if (cv.WorkHistory.Count > 0)
            focusAreas.Add($"Discuss recent role at {cv.WorkHistory[0].Company} - {cv.WorkHistory[0].Position}");

        focusAreas.Add("Assess cultural fit and motivation");
        focusAreas.Add("Discuss salary expectations and availability");

        return focusAreas;
    }

    private string GenerateCompensationInsights(CVMetadata cv, JobDescriptionMetadata jd)
    {
        if (jd.MinSalary.HasValue && jd.MaxSalary.HasValue)
        {
            var midpoint = (jd.MinSalary.Value + jd.MaxSalary.Value) / 2;
            
            if (cv.YearsOfExperience.HasValue && cv.YearsOfExperience.Value > (jd.MaxYearsExperience ?? jd.MinYearsExperience ?? 0))
                return $"Budget: {jd.Currency}{jd.MinSalary:N0}-{jd.MaxSalary:N0}. May expect higher due to experience.";
            else
                return $"Budget: {jd.Currency}{jd.MinSalary:N0}-{jd.MaxSalary:N0}. Candidate likely aligns with range.";
        }

        return "Salary information not specified in job description";
    }

    private List<string> GenerateNextSteps(CVMetadata cv, JobDescriptionMetadata jd)
    {
        return new List<string>
        {
            "1. Schedule phone screening interview",
            "2. Prepare questions on missing skills",
            "3. Check references from recent employers",
            "4. Discuss compensation expectations",
            "5. Assess availability and notice period"
        };
    }

    private List<string> GenerateTrainingRecommendations(List<string> missingSkills)
    {
        var recommendations = new List<string>();

        foreach (var skill in missingSkills.Take(5))
        {
            recommendations.Add($"Training path for {skill}: Online courses, certifications, or mentorship");
        }

        if (recommendations.Count == 0)
            recommendations.Add("No training required - candidate has all key skills");

        return recommendations;
    }

    private double CalculateOverallScore(CVAnalysisResult result)
    {
        return result.SkillsGapAnalysis?.MatchRate ?? 0.5;
    }

    private string GenerateBatchSummary(List<CVAnalysisResult> results)
    {
        if (results.Count == 0)
            return "No candidates analyzed";

        var strongCandidates = results.Count(r => r.OverallRecommendation.StartsWith("STRONG"));
        var goodCandidates = results.Count(r => r.OverallRecommendation.StartsWith("GOOD"));
        var avgMatchRate = results.Average(r => r.SkillsGapAnalysis?.MatchRate ?? 0);

        return $"Analyzed {results.Count} candidates: {strongCandidates} strong, {goodCandidates} good matches. " +
               $"Average skill match rate: {avgMatchRate:P0}";
    }
}

// Supporting classes
public class CVAnalysisResult
{
    public Guid CVId { get; set; }
    public Guid JobDescriptionId { get; set; }
    public string CandidateName { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public DateTime AnalysisDate { get; set; }
    public string OverallRecommendation { get; set; } = string.Empty;
    public List<string> StrengthsAnalysis { get; set; } = new();
    public List<string> WeaknessesAnalysis { get; set; } = new();
    public SkillsGapAnalysis? SkillsGapAnalysis { get; set; }
    public string ExperienceAnalysis { get; set; } = string.Empty;
    public List<string> InterviewFocusAreas { get; set; } = new();
    public string CompensationInsights { get; set; } = string.Empty;
    public List<string> NextSteps { get; set; } = new();
}

public class SkillsGapAnalysis
{
    public List<string> MatchedRequiredSkills { get; set; } = new();
    public List<string> MissingRequiredSkills { get; set; } = new();
    public List<string> AdditionalSkills { get; set; } = new();
    public double MatchRate { get; set; }
    public List<string> TrainingRecommendations { get; set; } = new();
}

public class BatchAnalysisResult
{
    public Guid JobDescriptionId { get; set; }
    public int TotalCVsAnalyzed { get; set; }
    public int SuccessfulAnalyses { get; set; }
    public List<CVAnalysisResult> TopCandidates { get; set; } = new();
    public string SummaryInsights { get; set; } = string.Empty;
    public DateTime AnalysisDate { get; set; }
}
