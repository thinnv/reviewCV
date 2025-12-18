using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.SemanticKernel;

namespace CVReviewSystem.DocumentParser.Services;

public class CVParsingService
{
    private readonly DocumentTextExtractor _textExtractor;
    private readonly Kernel _semanticKernel;
    private readonly ILogger<CVParsingService> _logger;
    private readonly IConfiguration _configuration;

    public CVParsingService(
        DocumentTextExtractor textExtractor,
        Kernel semanticKernel,
        ILogger<CVParsingService> logger,
        IConfiguration configuration)
    {
        _textExtractor = textExtractor;
        _semanticKernel = semanticKernel;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task<CVMetadata> ParseCVAsync(Guid documentId, Stream documentStream, string contentType)
    {
        try
        {
            _logger.LogInformation("Starting CV parsing for {DocumentId}", documentId);

            // Extract text from document
            var text = await _textExtractor.ExtractTextAsync(documentStream, contentType);
            
            // Use AI to extract CV metadata
            var metadata = await ExtractCVMetadataWithAIAsync(text);
            
            _logger.LogInformation("CV parsing completed for {DocumentId}. Candidate: {CandidateName}", 
                documentId, metadata.CandidateName ?? "Unknown");
            
            return metadata;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to parse CV {DocumentId}", documentId);
            throw;
        }
    }

    public async Task<JobDescriptionMetadata> ParseJobDescriptionAsync(Guid documentId, Stream documentStream, string contentType)
    {
        try
        {
            _logger.LogInformation("Starting Job Description parsing for {DocumentId}", documentId);

            // Extract text from document
            var text = await _textExtractor.ExtractTextAsync(documentStream, contentType);
            
            // Use AI to extract JD metadata
            var metadata = await ExtractJDMetadataWithAIAsync(text);
            
            _logger.LogInformation("Job Description parsing completed for {DocumentId}. Position: {JobTitle}", 
                documentId, metadata.JobTitle ?? "Unknown");
            
            return metadata;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to parse Job Description {DocumentId}", documentId);
            throw;
        }
    }

    private async Task<CVMetadata> ExtractCVMetadataWithAIAsync(string text)
    {
        try
        {
            var chatCompletionService = _semanticKernel.Services.GetService(typeof(Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService));
            
            if (chatCompletionService == null)
            {
                _logger.LogWarning("No AI services available, falling back to rule-based CV extraction");
                return ExtractCVMetadataWithRules(text);
            }

            var textSample = text.Substring(0, Math.Min(text.Length, 20000));
            
            var prompt = $@"You are an expert CV/Resume analysis AI. Extract comprehensive information from this CV.

CV TEXT:
{textSample}

EXTRACTION RULES:

1. CANDIDATE INFO:
   - Name: Full name (usually at top of CV)
   - Email: Look for email addresses
   - Phone: Extract phone numbers

2. EXPERIENCE:
   - Calculate total years by summing all work positions
   - For current positions (""Present"", ""Current""), estimate from start date to now

3. SKILLS:
   - Technical Skills: Programming languages, frameworks, tools, technologies
   - Soft Skills: Leadership, communication, problem-solving, etc.
   - All Skills: Combined list of both

4. WORK HISTORY:
   - Extract all work experience with dates, company, position, responsibilities
   - List key achievements for each role

5. EDUCATION:
   - All degrees, institutions, graduation dates, fields of study, GPA if mentioned

6. CERTIFICATIONS:
   - Professional certifications, training programs, licenses

7. SUMMARY:
   - Professional summary or objective if stated, otherwise create brief summary

Return ONLY a JSON object (no markdown, no explanations):
{{
    ""candidateName"": ""Full Name"",
    ""email"": ""email@example.com"",
    ""phone"": ""+1-xxx-xxx-xxxx"",
    ""yearsOfExperience"": numeric_value,
    ""skills"": [""skill1"", ""skill2""],
    ""technicalSkills"": [""Python"", ""C#"", ""AWS""],
    ""softSkills"": [""Leadership"", ""Communication""],
    ""workHistory"": [
        {{
            ""company"": ""Company Name"",
            ""position"": ""Job Title"",
            ""startDate"": ""YYYY-MM-DD or null"",
            ""endDate"": ""YYYY-MM-DD or null"",
            ""description"": ""Brief description"",
            ""achievements"": [""achievement1"", ""achievement2""]
        }}
    ],
    ""educationHistory"": [
        {{
            ""institution"": ""University Name"",
            ""degree"": ""Bachelor of Science"",
            ""fieldOfStudy"": ""Computer Science"",
            ""graduationDate"": ""YYYY-MM-DD or null"",
            ""gpa"": ""3.8/4.0 or null""
        }}
    ],
    ""certifications"": [""AWS Certified"", ""PMP""],
    ""summary"": ""Brief professional summary""
}}

Return ONLY valid JSON.";

            _logger.LogDebug("Sending CV parsing prompt to AI");

            #pragma warning disable SKEXP0001
            var chatService = (Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService)chatCompletionService;
            var chatHistory = new Microsoft.SemanticKernel.ChatCompletion.ChatHistory();
            chatHistory.AddUserMessage(prompt);
            
            var temperature = float.TryParse(_configuration["AI:Temperature"], out var temp) ? temp : 0.1f;
            var executionSettings = new Microsoft.SemanticKernel.PromptExecutionSettings
            {
                ExtensionData = new Dictionary<string, object>
                {
                    ["temperature"] = temperature
                }
            };
            
            var chatResults = await chatService.GetChatMessageContentsAsync(
                chatHistory, 
                executionSettings: executionSettings,
                kernel: _semanticKernel);
            
            if (chatResults == null || !chatResults.Any())
            {
                _logger.LogWarning("AI returned empty results, using rule-based extraction");
                return ExtractCVMetadataWithRules(text);
            }
            
            var rawResponse = chatResults.LastOrDefault()?.Content ?? "{}";
            
            // Clean JSON response
            var jsonMatch = Regex.Match(rawResponse, @"\{[\s\S]*\}", RegexOptions.Multiline);
            var jsonResponse = jsonMatch.Success ? jsonMatch.Value : rawResponse;
            
            _logger.LogDebug("Parsing AI response JSON for CV metadata");
            
            var jsonDoc = JsonDocument.Parse(jsonResponse);
            var root = jsonDoc.RootElement;

            var workHistory = new List<WorkExperience>();
            if (root.TryGetProperty("workHistory", out var workEl) && workEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var work in workEl.EnumerateArray())
                {
                    workHistory.Add(new WorkExperience(
                        work.TryGetProperty("company", out var comp) ? comp.GetString() ?? "" : "",
                        work.TryGetProperty("position", out var pos) ? pos.GetString() ?? "" : "",
                        ParseDateTimeOrNull(work, "startDate"),
                        ParseDateTimeOrNull(work, "endDate"),
                        work.TryGetProperty("description", out var desc) ? desc.GetString() : null,
                        ParseStringArray(work, "achievements")
                    ));
                }
            }

            var educationHistory = new List<Education>();
            if (root.TryGetProperty("educationHistory", out var eduEl) && eduEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var edu in eduEl.EnumerateArray())
                {
                    educationHistory.Add(new Education(
                        edu.TryGetProperty("institution", out var inst) ? inst.GetString() ?? "" : "",
                        edu.TryGetProperty("degree", out var deg) ? deg.GetString() ?? "" : "",
                        edu.TryGetProperty("fieldOfStudy", out var field) ? field.GetString() : null,
                        ParseDateTimeOrNull(edu, "graduationDate"),
                        edu.TryGetProperty("gpa", out var gpa) ? gpa.GetString() : null
                    ));
                }
            }

            return new CVMetadata(
                root.TryGetProperty("candidateName", out var name) ? name.GetString() : null,
                root.TryGetProperty("email", out var email) ? email.GetString() : null,
                root.TryGetProperty("phone", out var phone) ? phone.GetString() : null,
                root.TryGetProperty("yearsOfExperience", out var years) ? years.GetInt32() : null,
                ParseStringArray(root, "skills"),
                ParseStringArray(root, "technicalSkills"),
                ParseStringArray(root, "softSkills"),
                workHistory,
                educationHistory,
                ParseStringArray(root, "certifications"),
                root.TryGetProperty("summary", out var summary) ? summary.GetString() : null,
                new Dictionary<string, object>()
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI CV extraction failed, falling back to rule-based");
            return ExtractCVMetadataWithRules(text);
        }
    }

    private async Task<JobDescriptionMetadata> ExtractJDMetadataWithAIAsync(string text)
    {
        try
        {
            var chatCompletionService = _semanticKernel.Services.GetService(typeof(Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService));
            
            if (chatCompletionService == null)
            {
                _logger.LogWarning("No AI services available, falling back to rule-based JD extraction");
                return ExtractJDMetadataWithRules(text);
            }

            var textSample = text.Substring(0, Math.Min(text.Length, 15000));
            
            var prompt = $@"You are an expert Job Description analysis AI. Extract comprehensive information.

JOB DESCRIPTION TEXT:
{textSample}

EXTRACTION RULES:

1. JOB INFO:
   - Job Title: Exact position title
   - Company: Company name
   - Department: Team or department
   - Location: City, state, or ""Remote""
   - Employment Type: Full-time, Part-time, Contract, etc.

2. EXPERIENCE REQUIREMENTS:
   - Min Years: Minimum required experience
   - Max Years: Maximum or preferred experience (if mentioned)

3. SKILLS:
   - Required Skills: Must-have technical and soft skills
   - Preferred Skills: Nice-to-have skills

4. EDUCATION:
   - Required education levels (Bachelor's, Master's, etc.)

5. COMPENSATION:
   - Salary range if mentioned
   - Currency

Return ONLY a JSON object (no markdown):
{{
    ""jobTitle"": ""Position Title"",
    ""company"": ""Company Name"",
    ""department"": ""Department Name or null"",
    ""location"": ""City, State or Remote"",
    ""employmentType"": ""Full-time"",
    ""minYearsExperience"": numeric_or_null,
    ""maxYearsExperience"": numeric_or_null,
    ""requiredSkills"": [""skill1"", ""skill2""],
    ""preferredSkills"": [""skill3"", ""skill4""],
    ""requiredEducation"": [""Bachelor's in Computer Science""],
    ""description"": ""Brief job summary"",
    ""minSalary"": numeric_or_null,
    ""maxSalary"": numeric_or_null,
    ""currency"": ""USD or null""
}}

Return ONLY valid JSON.";

            _logger.LogDebug("Sending JD parsing prompt to AI");

            #pragma warning disable SKEXP0001
            var chatService = (Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService)chatCompletionService;
            var chatHistory = new Microsoft.SemanticKernel.ChatCompletion.ChatHistory();
            chatHistory.AddUserMessage(prompt);
            
            var temperature = float.TryParse(_configuration["AI:Temperature"], out var temp) ? temp : 0.1f;
            var executionSettings = new Microsoft.SemanticKernel.PromptExecutionSettings
            {
                ExtensionData = new Dictionary<string, object>
                {
                    ["temperature"] = temperature
                }
            };
            
            var chatResults = await chatService.GetChatMessageContentsAsync(
                chatHistory, 
                executionSettings: executionSettings,
                kernel: _semanticKernel);
            
            if (chatResults == null || !chatResults.Any())
            {
                _logger.LogWarning("AI returned empty results, using rule-based extraction");
                return ExtractJDMetadataWithRules(text);
            }
            
            var rawResponse = chatResults.LastOrDefault()?.Content ?? "{}";
            
            // Clean JSON response
            var jsonMatch = Regex.Match(rawResponse, @"\{[\s\S]*\}", RegexOptions.Multiline);
            var jsonResponse = jsonMatch.Success ? jsonMatch.Value : rawResponse;
            
            _logger.LogDebug("Parsing AI response JSON for JD metadata");
            
            var jsonDoc = JsonDocument.Parse(jsonResponse);
            var root = jsonDoc.RootElement;

            return new JobDescriptionMetadata(
                root.TryGetProperty("jobTitle", out var title) ? title.GetString() : null,
                root.TryGetProperty("company", out var company) ? company.GetString() : null,
                root.TryGetProperty("department", out var dept) ? dept.GetString() : null,
                root.TryGetProperty("location", out var loc) ? loc.GetString() : null,
                root.TryGetProperty("employmentType", out var empType) ? empType.GetString() : null,
                root.TryGetProperty("minYearsExperience", out var minYears) && minYears.ValueKind == JsonValueKind.Number ? minYears.GetInt32() : null,
                root.TryGetProperty("maxYearsExperience", out var maxYears) && maxYears.ValueKind == JsonValueKind.Number ? maxYears.GetInt32() : null,
                ParseStringArray(root, "requiredSkills"),
                ParseStringArray(root, "preferredSkills"),
                ParseStringArray(root, "requiredEducation"),
                root.TryGetProperty("description", out var desc) ? desc.GetString() : null,
                root.TryGetProperty("minSalary", out var minSal) && minSal.ValueKind == JsonValueKind.Number ? minSal.GetDecimal() : null,
                root.TryGetProperty("maxSalary", out var maxSal) && maxSal.ValueKind == JsonValueKind.Number ? maxSal.GetDecimal() : null,
                root.TryGetProperty("currency", out var curr) ? curr.GetString() : null,
                new Dictionary<string, object>()
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI JD extraction failed, falling back to rule-based");
            return ExtractJDMetadataWithRules(text);
        }
    }

    private CVMetadata ExtractCVMetadataWithRules(string text)
    {
        _logger.LogInformation("Using rule-based CV extraction");
        
        // Extract email
        var emailMatch = Regex.Match(text, @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Z|a-z]{2,}\b");
        var email = emailMatch.Success ? emailMatch.Value : null;

        // Extract phone
        var phoneMatch = Regex.Match(text, @"(\+?\d{1,3}[-.\s]?)?\(?\d{3}\)?[-.\s]?\d{3}[-.\s]?\d{4}");
        var phone = phoneMatch.Success ? phoneMatch.Value : null;

        // Extract name (first line often contains name)
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var candidateName = lines.FirstOrDefault()?.Trim();

        // Extract skills (look for common skill keywords)
        var skills = ExtractSkills(text);

        return new CVMetadata(
            candidateName,
            email,
            phone,
            null, // years of experience
            skills,
            new List<string>(), // technical skills
            new List<string>(), // soft skills
            new List<WorkExperience>(),
            new List<Education>(),
            new List<string>(), // certifications
            "Parsed using rule-based extraction",
            new Dictionary<string, object>()
        );
    }

    private JobDescriptionMetadata ExtractJDMetadataWithRules(string text)
    {
        _logger.LogInformation("Using rule-based JD extraction");
        
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var jobTitle = lines.FirstOrDefault()?.Trim();

        // Extract years of experience
        var experienceMatch = Regex.Match(text, @"(\d+)\+?\s*years?\s+(?:of\s+)?experience", RegexOptions.IgnoreCase);
        int? minYears = experienceMatch.Success ? int.Parse(experienceMatch.Groups[1].Value) : null;

        var skills = ExtractSkills(text);

        return new JobDescriptionMetadata(
            jobTitle,
            null, // company
            null, // department
            null, // location
            null, // employment type
            minYears,
            null, // max years
            skills, // required skills
            new List<string>(), // preferred skills
            new List<string>(), // required education
            "Parsed using rule-based extraction",
            null, // min salary
            null, // max salary
            null, // currency
            new Dictionary<string, object>()
        );
    }

    private List<string> ExtractSkills(string text)
    {
        var skills = new List<string>();
        var commonSkills = new[]
        {
            "Python", "Java", "C#", "JavaScript", "TypeScript", "React", "Angular", "Vue",
            "Node.js", ".NET", "SQL", "MongoDB", "AWS", "Azure", "Docker", "Kubernetes",
            "Git", "Agile", "Scrum", "Leadership", "Communication", "Problem-solving"
        };

        foreach (var skill in commonSkills)
        {
            if (text.Contains(skill, StringComparison.OrdinalIgnoreCase))
            {
                skills.Add(skill);
            }
        }

        return skills;
    }

    private List<string> ParseStringArray(JsonElement element, string propertyName)
    {
        var result = new List<string>();
        if (element.TryGetProperty(propertyName, out var arrayEl) && arrayEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arrayEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var value = item.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                        result.Add(value);
                }
            }
        }
        return result;
    }

    private DateTime? ParseDateTimeOrNull(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var dateEl) && 
            dateEl.ValueKind == JsonValueKind.String &&
            DateTime.TryParse(dateEl.GetString(), out var date))
        {
            return date;
        }
        return null;
    }
}
