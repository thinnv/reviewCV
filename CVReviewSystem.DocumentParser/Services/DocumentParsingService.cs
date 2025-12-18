using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using Microsoft.SemanticKernel;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CVReviewSystem.DocumentParser.Services;

public class DocumentTextExtractor
{
    public async Task<string> ExtractTextAsync(Stream documentStream, string contentType)
    {
        return contentType.ToLowerInvariant() switch
        {
            "application/pdf" => await ExtractPdfTextAsync(documentStream),
            "application/msword" or 
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document" 
                => await ExtractWordTextAsync(documentStream),
            "text/plain" => await ExtractPlainTextAsync(documentStream),
            _ => throw new NotSupportedException($"Content type {contentType} is not supported")
        };
    }

    private async Task<string> ExtractPdfTextAsync(Stream pdfStream)
    {
        var text = new StringBuilder();
        
        using var pdfReader = new PdfReader(pdfStream);
        using var pdfDocument = new PdfDocument(pdfReader);
        
        for (int i = 1; i <= pdfDocument.GetNumberOfPages(); i++)
        {
            var page = pdfDocument.GetPage(i);
            var strategy = new SimpleTextExtractionStrategy();
            var pageText = PdfTextExtractor.GetTextFromPage(page, strategy);
            text.AppendLine(pageText);
        }
        
        return text.ToString();
    }

    private async Task<string> ExtractWordTextAsync(Stream wordStream)
    {
        var text = new StringBuilder();
        
        using var document = WordprocessingDocument.Open(wordStream, false);
        if (document.MainDocumentPart?.Document.Body != null)
        {
            foreach (var paragraph in document.MainDocumentPart.Document.Body.Elements<Paragraph>())
            {
                text.AppendLine(paragraph.InnerText);
            }
        }
        
        return text.ToString();
    }

    private async Task<string> ExtractPlainTextAsync(Stream plainTextStream)
    {
        using var reader = new StreamReader(plainTextStream);
        return await reader.ReadToEndAsync();
    }
}

public class DocumentParsingService : IDocumentParsingService
{
    private readonly DocumentTextExtractor _textExtractor;
    private readonly Kernel _semanticKernel;
    private readonly ILogger<DocumentParsingService> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public DocumentParsingService(
        DocumentTextExtractor textExtractor,
        Kernel semanticKernel,
        ILogger<DocumentParsingService> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _textExtractor = textExtractor;
        _semanticKernel = semanticKernel;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<CVMetadata> ParseDocumentAsync(Guid documentId)
    {
        try
        {
            _logger.LogInformation("Starting document parsing for {DocumentId}", documentId);

            // Get document content (this would integrate with DocumentUpload service)
            var documentContent = await GetDocumentContentAsync(documentId);
            
            // Extract text from document
            var text = await _textExtractor.ExtractTextAsync(documentContent.Stream, documentContent.ContentType);
            
            // Use AI to extract metadata
            var metadata = await ExtractMetadataWithAIAsync(text);
            
            _logger.LogInformation("Document parsing completed for {DocumentId}", documentId);
            return metadata;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to parse document {DocumentId}", documentId);
            throw;
        }
    }

    public async Task<List<DocumentChunk>> ChunkDocumentAsync(Guid documentId)
    {
        try
        {
            _logger.LogInformation("Starting document chunking for {DocumentId}", documentId);

            var documentContent = await GetDocumentContentAsync(documentId);
            var text = await _textExtractor.ExtractTextAsync(documentContent.Stream, documentContent.ContentType);
            
            var chunks = await ChunkTextWithAIAsync(text, documentId);
            
            _logger.LogInformation("Document chunking completed for {DocumentId}. Created {ChunkCount} chunks", 
                documentId, chunks.Count);
            
            return chunks;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to chunk document {DocumentId}", documentId);
            throw;
        }
    }

    public async Task<ProcessingStatus> GetParsingStatusAsync(Guid documentId)
    {
        // This would typically check a database or cache for status
        // For now, returning a mock status
        return new ProcessingStatus(
            documentId,
            "Parsing",
            0.75f,
            "Extracting CV metadata",
            DateTime.UtcNow
        );
    }

    public async Task<bool> SaveMetadataAsync(Guid documentId, CVMetadata metadata)
    {
        try
        {
            _logger.LogInformation("Saving metadata for document {DocumentId}", documentId);
            
            var documentUploadUrl = _configuration["Services:DocumentUpload"] ?? "http://localhost:7048";
            var httpClient = _httpClientFactory.CreateClient();
            
            var content = new StringContent(
                JsonSerializer.Serialize(metadata), 
                System.Text.Encoding.UTF8, 
                "application/json");
            
            var response = await httpClient.PutAsync(
                $"{documentUploadUrl}/api/Documents/{documentId}/metadata", 
                content);
            
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation("Metadata saved successfully for document {DocumentId}", documentId);
                return true;
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                _logger.LogWarning("Failed to save metadata for document {DocumentId}: {StatusCode} - {Error}", 
                    documentId, response.StatusCode, errorContent);
                return false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving metadata for document {DocumentId}", documentId);
            return false;
        }
    }

    private async Task<CVMetadata> ExtractMetadataWithAIAsync(string text)
    {
        try
        {
            if (_semanticKernel == null)
            {
                _logger.LogWarning("Semantic Kernel is not initialized, falling back to rule-based extraction");
                return ExtractMetadataWithRulesAsync(text);
            }

            // Check if chat completion service is available
            var chatCompletionService = _semanticKernel.Services.GetService(typeof(Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService));
            
            if (chatCompletionService == null)
            {
                _logger.LogWarning("No AI services available in kernel, falling back to rule-based extraction");
                return ExtractMetadataWithRulesAsync(text);
            }

            // Use more text for better context on CVs
            // CVs typically have multiple sections that need full context
            var textSample = text.Substring(0, Math.Min(text.Length, 15000));
            
            // If we had to truncate, try to end at a clean boundary
            if (textSample.Length < text.Length && textSample.Length > 1000)
            {
                // Try to end at paragraph break
                var lastDoubleNewline = textSample.LastIndexOf("\n\n");
                if (lastDoubleNewline > textSample.Length - 500) // Within last 500 chars
                {
                    textSample = textSample.Substring(0, lastDoubleNewline);
                }
            }
            
            var prompt = $@"You are an expert CV/Resume analysis AI. Extract comprehensive metadata from this CV.

CV TEXT:
{textSample}

EXTRACTION RULES:

1. CANDIDATE NAME: Full name from the top of the CV
2. EMAIL: Email address (format: name@domain.com)
3. PHONE: Phone number in any format
4. YEARS OF EXPERIENCE: Calculate total years of professional work experience
   - Count from earliest job to most recent
   - Round to nearest whole number
   - If not explicitly stated, estimate from work history dates
5. SKILLS: Extract ALL skills mentioned
   - Programming languages (Python, Java, JavaScript, C++, etc.)
   - Frameworks and libraries (React, Angular, Django, Spring, etc.)
   - Tools and platforms (Docker, Kubernetes, AWS, Azure, Git, etc.)
   - Databases (MySQL, PostgreSQL, MongoDB, etc.)
   - Methodologies (Agile, Scrum, TDD, CI/CD, etc.)
6. TECHNICAL SKILLS: Subset of skills - technical/hard skills only
7. SOFT SKILLS: Leadership, communication, teamwork, problem-solving, etc.
8. CERTIFICATIONS: AWS Certified, PMP, Scrum Master, etc.
9. SUMMARY: Professional summary or objective statement (if present)

Return ONLY a JSON object (no markdown, no explanations):
{{
    ""candidateName"": ""Full Name"",
    ""email"": ""email@example.com or null"",
    ""phone"": ""phone number or null"",
    ""yearsOfExperience"": number_or_null,
    ""skills"": [""skill1"", ""skill2"", ""skill3""],
    ""technicalSkills"": [""Python"", ""AWS"", ""Docker""],
    ""softSkills"": [""Leadership"", ""Communication""],
    ""certifications"": [""cert1"", ""cert2""],
    ""summary"": ""Professional summary text or null""
}}

EXAMPLES:
{{
    ""candidateName"": ""John Smith"",
    ""email"": ""john.smith@email.com"",
    ""phone"": ""555-123-4567"",
    ""yearsOfExperience"": 8,
    ""skills"": [""Python"", ""Java"", ""AWS"", ""Docker"", ""Kubernetes"", ""React"", ""Leadership""],
    ""technicalSkills"": [""Python"", ""Java"", ""AWS"", ""Docker"", ""Kubernetes"", ""React""],
    ""softSkills"": [""Leadership"", ""Team Management"", ""Communication""],
    ""certifications"": [""AWS Certified Solutions Architect"", ""Certified Scrum Master""],
    ""summary"": ""Experienced software engineer with 8+ years developing scalable web applications""
}}

Return ONLY valid JSON, nothing else.";

            _logger.LogDebug("Sending enhanced prompt to AI for metadata extraction. Text length: {Length}", textSample.Length);

            // Use IChatCompletionService directly
            #pragma warning disable SKEXP0001
            var chatService = (Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService)chatCompletionService;
            var chatHistory = new Microsoft.SemanticKernel.ChatCompletion.ChatHistory();
            chatHistory.AddUserMessage(prompt);
            
            _logger.LogDebug("Invoking AI chat completion service...");
            
            // Configure execution settings with low temperature for deterministic responses
            var temperature = float.TryParse(_configuration["AI:Temperature"], out var temp) ? temp : 0.1f;
            var executionSettings = new Microsoft.SemanticKernel.PromptExecutionSettings
            {
                ExtensionData = new Dictionary<string, object>
                {
                    ["temperature"] = temperature // Configurable temperature (default 0.1 for deterministic extraction)
                }
            };
            
            _logger.LogDebug("Using AI temperature: {Temperature}", temperature);
            
            var chatResults = await chatService.GetChatMessageContentsAsync(
                chatHistory, 
                executionSettings: executionSettings,
                kernel: _semanticKernel);
            
            // Log detailed response information
            _logger.LogDebug("Chat results received. Count: {Count}", chatResults?.Count ?? 0);
            
            if (chatResults == null || !chatResults.Any())
            {
                _logger.LogWarning("AI returned null or empty chat results. Falling back to rule-based extraction");
                return ExtractMetadataWithRulesAsync(text);
            }
            
            var lastMessage = chatResults.LastOrDefault();
            if (lastMessage == null)
            {
                _logger.LogWarning("Last message in chat results is null. Falling back to rule-based extraction");
                return ExtractMetadataWithRulesAsync(text);
            }
            
            var rawResponse = lastMessage.Content ?? "{}";
            _logger.LogDebug("Last message content length: {Length}, IsEmpty: {IsEmpty}", 
                rawResponse?.Length ?? 0, 
                string.IsNullOrWhiteSpace(rawResponse));
            
            if (string.IsNullOrWhiteSpace(rawResponse))
            {
                _logger.LogWarning("AI returned empty content. Falling back to rule-based extraction");
                return ExtractMetadataWithRulesAsync(text);
            }
            #pragma warning restore SKEXP0001
            
            _logger.LogDebug("Received raw AI response (length: {Length}): {Response}", 
                rawResponse.Length, 
                rawResponse.Length > 500 ? rawResponse.Substring(0, 500) + "..." : rawResponse);

            // Clean up the response - remove markdown code blocks if present
            var jsonResponse = CleanJsonResponse(rawResponse);
            
            _logger.LogDebug("Cleaned JSON response: {Response}", jsonResponse);

            try
            {
                var jsonDoc = JsonDocument.Parse(jsonResponse);
                var root = jsonDoc.RootElement;
                
                var metadata = new CVMetadata(
                    root.TryGetProperty("candidateName", out var candidateName) && candidateName.ValueKind != JsonValueKind.Null 
                        ? candidateName.GetString() : null,
                    root.TryGetProperty("email", out var email) && email.ValueKind != JsonValueKind.Null
                        ? email.GetString() : null,
                    root.TryGetProperty("phone", out var phone) && phone.ValueKind != JsonValueKind.Null
                        ? phone.GetString() : null,
                    root.TryGetProperty("yearsOfExperience", out var yearsExp) && yearsExp.ValueKind == JsonValueKind.Number
                        ? yearsExp.GetInt32() : null,
                    root.TryGetProperty("skills", out var skills) && skills.ValueKind == JsonValueKind.Array
                        ? skills.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.String).Select(p => p.GetString()!).ToList() : new List<string>(),
                    root.TryGetProperty("technicalSkills", out var techSkills) && techSkills.ValueKind == JsonValueKind.Array
                        ? techSkills.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!).ToList() : new List<string>(),
                    root.TryGetProperty("softSkills", out var softSkills) && softSkills.ValueKind == JsonValueKind.Array
                        ? softSkills.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!).ToList() : new List<string>(),
                    new List<WorkExperience>(),
                    new List<Education>(),
                    root.TryGetProperty("certifications", out var certs) && certs.ValueKind == JsonValueKind.Array
                        ? certs.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!).ToList() : new List<string>(),
                    root.TryGetProperty("summary", out var summary) && summary.ValueKind != JsonValueKind.Null
                        ? summary.GetString() : null,
                    new Dictionary<string, object>
                    {
                        ["extractionMethod"] = "ai",
                        ["extractionDate"] = DateTime.UtcNow,
                        ["aiModel"] = _configuration["AI:Gemini:Model"] ?? "unknown",
                        ["textSampleLength"] = textSample.Length
                    }
                );
                
                _logger.LogInformation("Successfully extracted metadata using AI. Candidate: {Name}, Skills: {SkillCount}, Years Exp: {YearsExp}", 
                    metadata.CandidateName ?? "None", 
                    metadata.Skills.Count, 
                    metadata.YearsOfExperience ?? 0);
                
                return metadata;
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Failed to parse AI response as JSON. Raw response: {Response}. Falling back to rule-based extraction", rawResponse);
                return ExtractMetadataWithRulesAsync(text);
            }
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("ITextGenerationService"))
        {
            _logger.LogError(ex, "ITextGenerationService not registered. AI Provider might not be properly configured. Falling back to rule-based extraction");
            return ExtractMetadataWithRulesAsync(text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during AI metadata extraction. Text length: {Length}. Error: {Error}. Falling back to rule-based extraction", 
                text.Length, ex.Message);
            return ExtractMetadataWithRulesAsync(text);
        }
    }

    private async Task<ChunkType> ClassifyChunkTypeAsync(string chunkText)
    {
        try
        {
            if (_semanticKernel == null)
            {
                _logger.LogWarning("Semantic Kernel is not initialized, using default chunk type");
                return ChunkType.Other;
            }

            // Check if chat completion service is available
            var chatCompletionService = _semanticKernel.Services.GetService(typeof(Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService));
            
            if (chatCompletionService == null)
            {
                _logger.LogWarning("No AI services available, using default chunk type");
                return ChunkType.Other;
            }

            var textSample = chunkText.Substring(0, Math.Min(chunkText.Length, 800));
            var prompt = $@"Classify this CV/Resume text chunk into ONE category.

TEXT CHUNK:
{textSample}

CLASSIFICATION RULES:

Header: 
- Candidate name at the top
- Contact information (email, phone, address, LinkedIn, etc.)
- Personal details section
- Document title or header section

Summary:
- Professional summary or objective statement
- Career overview or profile
- About me section
- Executive summary or personal statement
- Usually 2-5 sentences describing career goals and qualifications

Experience:
- Work history and employment details
- Job titles, company names, dates
- Job responsibilities and achievements
- ""Work Experience"", ""Professional Experience"", ""Employment History""
- Bullet points describing job duties or accomplishments

Education:
- Academic qualifications and degrees
- Schools, universities, colleges attended
- Graduation dates, majors, GPA
- ""Education"", ""Academic Background"", ""Qualifications""
- Degree names (Bachelor, Master, PhD, etc.)

Skills:
- Technical skills list
- Programming languages, tools, frameworks
- Soft skills or competencies
- ""Skills"", ""Technical Skills"", ""Core Competencies""
- Lists of technologies, languages, or abilities

Section:
- Section headers or titles
- ""WORK EXPERIENCE"", ""EDUCATION"", ""SKILLS"", ""PROJECTS""
- Dividers between major CV sections

Requirements:
- Job requirements or expectations (if job description included)
- Preferred qualifications
- ""Requirements"", ""What we're looking for""

Other:
- Projects, certifications, awards, publications
- Hobbies, interests, references
- Any content not fitting above categories

EXAMPLES:
- ""John Smith\nSoftware Engineer\njohn@email.com | 555-1234"" = Header
- ""Experienced software engineer with 8+ years developing web applications..."" = Summary
- ""Senior Developer at Tech Corp\nJan 2020 - Present\n• Led team of 5..."" = Experience
- ""Master of Computer Science\nStanford University\n2015-2017"" = Education
- ""Python, Java, React, AWS, Docker, Kubernetes, SQL"" = Skills
- ""PROFESSIONAL EXPERIENCE"" = Section

Respond with ONLY ONE WORD: Header, Summary, Experience, Education, Skills, Section, Requirements, or Other";

            // Use IChatCompletionService directly
            #pragma warning disable SKEXP0001
            var chatService = (Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService)chatCompletionService;
            var chatHistory = new Microsoft.SemanticKernel.ChatCompletion.ChatHistory();
            chatHistory.AddUserMessage(prompt);
            
            // Configure execution settings with low temperature for deterministic classification
            var executionSettings = new Microsoft.SemanticKernel.PromptExecutionSettings
            {
                ExtensionData = new Dictionary<string, object>
                {
                    ["temperature"] = 0.1 // Low temperature for consistent chunk classification
                }
            };
            
            var chatResults = await chatService.GetChatMessageContentsAsync(
                chatHistory,
                executionSettings: executionSettings,
                kernel: _semanticKernel);
            
            // Better null handling
            if (chatResults == null || !chatResults.Any())
            {
                _logger.LogWarning("AI returned null or empty results for chunk classification, using default");
                return ChunkType.Other;
            }
            
            var lastMessage = chatResults.LastOrDefault();
            var rawClassification = lastMessage?.Content?.Trim() ?? "other";
            
            if (string.IsNullOrWhiteSpace(rawClassification))
            {
                _logger.LogWarning("AI returned empty classification, using default");
                return ChunkType.Other;
            }
            #pragma warning restore SKEXP0001
            
            // Clean up the classification - extract just the first word
            var classification = rawClassification
                .Split(new[] { ' ', '\n', '\r', ',', '.', ':', '-' }, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()
                ?.ToLowerInvariant() ?? "other";
            
            _logger.LogDebug("Chunk classified as: {Classification} (raw: {RawClassification}), First 100 chars: {Preview}", 
                classification, rawClassification, textSample.Substring(0, Math.Min(100, textSample.Length)));
            
            return classification switch
            {
                "header" => ChunkType.Header,
                "section" => ChunkType.Section,
                "experience" => ChunkType.Experience,
                "education" => ChunkType.Education,
                "skills" => ChunkType.Skills,
                "summary" => ChunkType.Summary,
                "requirements" => ChunkType.Requirements,
                _ => ChunkType.Other
            };
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("ITextGenerationService"))
        {
            _logger.LogWarning(ex, "ITextGenerationService not available, using default chunk type");
            return ChunkType.Other;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error classifying chunk type, using default. Chunk length: {Length}, Error: {Error}", 
                chunkText.Length, ex.Message);
            return ChunkType.Other;
        }
    }

    private string CleanJsonResponse(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
        {
            return "{}";
        }

        // Remove markdown code blocks (```json ... ``` or ``` ... ```)
        var cleaned = response.Trim();
        
        // Check for markdown code blocks
        if (cleaned.StartsWith("```"))
        {
            // Remove opening ```json or ```
            var lines = cleaned.Split('\n');
            if (lines.Length > 0)
            {
                var firstLine = lines[0].Trim();
                if (firstLine.StartsWith("```"))
                {
                    cleaned = string.Join('\n', lines.Skip(1));
                }
            }
            
            // Remove closing ```
            if (cleaned.EndsWith("```"))
            {
                cleaned = cleaned.Substring(0, cleaned.LastIndexOf("```")).Trim();
            }
        }

        // Find the first { and last } to extract just the JSON object
        var firstBrace = cleaned.IndexOf('{');
        var lastBrace = cleaned.LastIndexOf('}');
        
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            cleaned = cleaned.Substring(firstBrace, lastBrace - firstBrace + 1);
        }

        return cleaned;
    }

    private string? ExtractCandidateName(string text)
    {
        // Strategy 1: Look for name at the very beginning of the CV (first 500 chars)
        var header = text.Substring(0, Math.Min(500, text.Length));
        
        // Pattern 1: Name typically appears in first few lines, often capitalized
        // Look for 2-4 capitalized words at the start (before contact info)
        var namePatterns = new[]
        {
            // Full name at start of document (2-4 words, all capitalized or title case)
            @"^\s*([A-Z][a-z]+(?:\s+[A-Z][a-z'.]+){1,3})(?=\s*\n|\s*\||\s*•|\s*-|\s*Email|\s*Phone|\s*@)",
            
            // Name followed by title/role
            @"^\s*([A-Z][a-z]+(?:\s+[A-Z][a-z'.]+){1,3})\s*[\n\r]+\s*[A-Z][a-z]+\s+(?:Developer|Engineer|Manager|Analyst|Designer|Consultant|Architect|Lead|Director|Specialist)",
            
            // Name: or NAME: pattern
            @"(?:Name|NAME|Full Name|FULL NAME):\s*([A-Z][a-z]+(?:\s+[A-Z][a-z'.]+){1,3})",
            
            // Curriculum Vitae header
            @"(?:Curriculum Vitae|CURRICULUM VITAE|Resume|RESUME)\s*[\n\r]+\s*([A-Z][a-z]+(?:\s+[A-Z][a-z'.]+){1,3})",
        };

        foreach (var pattern in namePatterns)
        {
            var match = Regex.Match(header, pattern, RegexOptions.Multiline);
            if (match.Success)
            {
                var name = match.Groups[1].Value.Trim();
                
                // Validate the name
                if (IsValidName(name))
                {
                    return name;
                }
            }
        }

        // Strategy 2: If no clear name found, look for capitalized name pattern in first 200 chars
        var firstLines = text.Substring(0, Math.Min(200, text.Length)).Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in firstLines.Take(3)) // Check first 3 lines
        {
            var trimmedLine = line.Trim();
            // Simple capitalized name (2-4 words)
            if (Regex.IsMatch(trimmedLine, @"^[A-Z][a-z]+(?:\s+[A-Z][a-z'.]+){1,3}$"))
            {
                if (IsValidName(trimmedLine))
                {
                    return trimmedLine;
                }
            }
        }

        return null;
    }

    private bool IsValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        // Name should be 2-50 characters
        if (name.Length < 2 || name.Length > 50)
            return false;

        // Should have at least 2 words (first and last name)
        var words = name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || words.Length > 4)
            return false;

        // Each word should start with capital letter
        if (!words.All(w => char.IsUpper(w[0])))
            return false;

        // Filter out common false positives
        var commonFalsePositives = new[] { "Curriculum Vitae", "Professional Summary", "Work Experience", 
            "Technical Skills", "Contact Information", "Personal Details", "Career Objective" };
        if (commonFalsePositives.Any(fp => name.Equals(fp, StringComparison.OrdinalIgnoreCase)))
            return false;

        return true;
    }

    private int? ExtractYearsOfExperience(string text)
    {
        // Pattern to find experience mentions
        var experiencePatterns = new[]
        {
            @"(\d+)\+?\s+years?\s+of\s+experience",
            @"experience:\s*(\d+)\+?\s+years?",
            @"(\d+)\+?\s+years?\s+experience"
        };

        foreach (var pattern in experiencePatterns)
        {
            var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var years))
            {
                return years;
            }
        }

        // Try to calculate from work history dates
        var datePattern = @"(\d{4})\s*[-–—]\s*(\d{4}|present|current)";
        var matches = Regex.Matches(text, datePattern, RegexOptions.IgnoreCase);
        
        if (matches.Count > 0)
        {
            int? earliestYear = null;
            int? latestYear = null;
            
            foreach (Match match in matches)
            {
                if (int.TryParse(match.Groups[1].Value, out var startYear))
                {
                    if (!earliestYear.HasValue || startYear < earliestYear)
                        earliestYear = startYear;
                    
                    var endYearStr = match.Groups[2].Value.ToLower();
                    int endYear;
                    if (endYearStr == "present" || endYearStr == "current")
                    {
                        endYear = DateTime.Now.Year;
                    }
                    else if (int.TryParse(endYearStr, out var parsedEndYear))
                    {
                        endYear = parsedEndYear;
                    }
                    else
                    {
                        continue;
                    }
                    
                    if (!latestYear.HasValue || endYear > latestYear)
                        latestYear = endYear;
                }
            }
            
            if (earliestYear.HasValue && latestYear.HasValue)
            {
                return latestYear.Value - earliestYear.Value;
            }
        }

        return null;
    }

    private List<string> ExtractSkills(string text)
    {
        var skills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        
        // Common technical skills patterns
        var skillPatterns = new[]
        {
            // Programming languages
            @"\b(Python|Java|JavaScript|TypeScript|C\+\+|C#|Ruby|Go|Rust|Swift|Kotlin|PHP|Scala|R|MATLAB)\b",
            // Frameworks
            @"\b(React|Angular|Vue|Django|Flask|Spring|Express|Node\.js|ASP\.NET|Laravel|Rails)\b",
            // Cloud & DevOps
            @"\b(AWS|Azure|GCP|Docker|Kubernetes|Jenkins|GitLab|CircleCI|Terraform|Ansible)\b",
            // Databases
            @"\b(MySQL|PostgreSQL|MongoDB|Redis|Elasticsearch|Oracle|SQL Server|Cassandra|DynamoDB)\b",
            // Tools & Technologies
            @"\b(Git|JIRA|Confluence|Linux|Unix|Nginx|Apache|REST|GraphQL|gRPC|Microservices)\b",
            // Methodologies
            @"\b(Agile|Scrum|Kanban|DevOps|CI/CD|TDD|BDD|Microservices|Serverless)\b"
        };

        foreach (var pattern in skillPatterns)
        {
            var matches = Regex.Matches(text, pattern, RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                if (match.Success)
                {
                    skills.Add(match.Groups[1].Value);
                }
            }
        }

        return skills.Take(50).ToList();
    }

    private List<string> ExtractCertifications(string text)
    {
        var certifications = new HashSet<string>();
        
        // Common certification patterns
        var certPatterns = new[]
        {
            // AWS Certifications
            @"(AWS\s+Certified\s+[^\n\r,]+)",
            // Microsoft Certifications
            @"(Microsoft\s+Certified\s+[^\n\r,]+)",
            @"(MCSE|MCSA|MCSD|Azure\s+[^\n\r,]+Certified)",
            // Google Certifications
            @"(Google\s+(?:Cloud\s+)?Certified\s+[^\n\r,]+)",
            // Project Management
            @"(PMP|PRINCE2|Certified\s+ScrumMaster|CSM|Agile\s+Certified)",
            // IT & Security
            @"(CISSP|CISM|CEH|CompTIA\s+[^\n\r,]+|Security\+|Network\+)",
            // General pattern
            @"(Certified\s+[A-Z][^\n\r,]{5,40})"
        };

        foreach (var pattern in certPatterns)
        {
            var matches = Regex.Matches(text, pattern, RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                if (match.Success)
                {
                    var cert = match.Groups[1].Value.Trim();
                    if (cert.Length > 5 && cert.Length < 100)
                    {
                        certifications.Add(cert);
                    }
                }
            }
        }

        return certifications.Take(15).ToList();
    }

    private CVMetadata ExtractMetadataWithRulesAsync(string text)
    {
        _logger.LogInformation("Using rule-based CV metadata extraction");

        try
        {
            var candidateName = ExtractCandidateName(text);
            var email = ExtractEmail(text);
            var phone = ExtractPhone(text);
            var yearsOfExperience = ExtractYearsOfExperience(text);
            var skills = ExtractSkills(text);
            var certifications = ExtractCertifications(text);
            
            // Technical skills are a subset of all skills
            var technicalSkills = skills.Take(30).ToList();
            
            // Extract soft skills from common patterns
            var softSkillPatterns = @"\b(leadership|communication|teamwork|problem[- ]solving|analytical|creative|adaptable|organized)\b";
            var softSkills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var softMatches = Regex.Matches(text, softSkillPatterns, RegexOptions.IgnoreCase);
            foreach (Match match in softMatches)
            {
                softSkills.Add(match.Groups[1].Value);
            }

            return new CVMetadata(
                candidateName,
                email,
                phone,
                yearsOfExperience,
                skills,
                technicalSkills,
                softSkills.ToList(),
                new List<WorkExperience>(),
                new List<Education>(),
                certifications,
                null, // summary
                new Dictionary<string, object>
                {
                    ["extractionMethod"] = "rule-based",
                    ["extractionDate"] = DateTime.UtcNow
                }
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in rule-based CV extraction");
            return CreateDefaultMetadata();
        }
    }

    private string? ExtractSummary(string text)
    {
        // Look for professional summary or objective
        var summaryPatterns = new[]
        {
            @"(?:PROFESSIONAL\s+SUMMARY|SUMMARY|PROFILE|OBJECTIVE|ABOUT\s+ME)[:\s]*([^\n]{100,500})",
            @"(?:CAREER\s+OBJECTIVE|CAREER\s+SUMMARY)[:\s]*([^\n]{100,500})"
        };

        foreach (var pattern in summaryPatterns)
        {
            var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (match.Success)
            {
                var summary = match.Groups[1].Value.Trim();
                if (summary.Length > 50 && summary.Length < 1000)
                {
                    return summary;
                }
            }
        }

        return null;
    }



    private string? ExtractEmail(string text)
    {
        var emailPattern = @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Z|a-z]{2,}\b";
        var match = Regex.Match(text, emailPattern);
        return match.Success ? match.Value : null;
    }

    private string? ExtractPhone(string text)
    {
        var phonePatterns = new[]
        {
            @"\+?\d{1,3}[-.\s]?\(?\d{1,4}\)?[-.\s]?\d{1,4}[-.\s]?\d{1,9}",
            @"\(\d{3}\)\s*\d{3}[-.\s]?\d{4}",
            @"\d{3}[-.\s]?\d{3}[-.\s]?\d{4}"
        };

        foreach (var pattern in phonePatterns)
        {
            var match = Regex.Match(text, pattern);
            if (match.Success)
            {
                return match.Value;
            }
        }

        return null;
    }

    private async Task<List<string>> CreateSemanticChunksAsync(string text)
    {
        _logger.LogInformation("Creating semantic chunks with improved section-based splitting");
        
        var chunks = new List<string>();
        const int maxChunkSize = 700; // Reduced from 1500 for better granularity
        const int minChunkSize = 100;
        
        // Strategy 1: Try to split on numbered sections (e.g., "1. SECTION", "2. SECTION")
        // This works best for structured contracts like the Software Development Agreement
        var sectionPattern = @"(?=(?:^|\r?\n)\s*\d+\.\s+[A-Z][A-Z\s]+(?:\r?\n|$))";
        var sections = Regex.Split(text, sectionPattern, RegexOptions.Multiline)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToList();
        
        _logger.LogDebug("Section-based split resulted in {SectionCount} potential sections", sections.Count);
        
        // If section-based splitting produced good results (more than 3 sections), use it
        if (sections.Count > 3)
        {
            _logger.LogInformation("Using section-based chunking with {SectionCount} sections", sections.Count);
            
            var currentChunk = new StringBuilder();
            
            foreach (var section in sections)
            {
                // If this section alone is too large, split it further
                if (section.Length > maxChunkSize)
                {
                    if (currentChunk.Length >= minChunkSize)
                    {
                        chunks.Add(currentChunk.ToString().Trim());
                        currentChunk.Clear();
                    }
                    
                    // Split large section by sentences
                    var sentences = Regex.Split(section, @"(?<=[.!?])\s+")
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .ToList();
                    
                    if (sentences.Count > 1)
                    {
                        var sentenceChunk = new StringBuilder();
                        foreach (var sentence in sentences)
                        {
                            if (sentenceChunk.Length + sentence.Length + 1 > maxChunkSize && sentenceChunk.Length > 0)
                            {
                                chunks.Add(sentenceChunk.ToString().Trim());
                                sentenceChunk.Clear();
                            }
                            if (sentenceChunk.Length > 0) sentenceChunk.Append(' ');
                            sentenceChunk.Append(sentence);
                        }
                        if (sentenceChunk.Length > 0)
                        {
                            chunks.Add(sentenceChunk.ToString().Trim());
                        }
                    }
                    else
                    {
                        chunks.Add(section.Trim());
                    }
                }
                // If adding this section would exceed max size, save current chunk first
                else if (currentChunk.Length > 0 && currentChunk.Length + section.Length + 2 > maxChunkSize)
                {
                    chunks.Add(currentChunk.ToString().Trim());
                    currentChunk.Clear();
                    currentChunk.Append(section);
                }
                // Otherwise, add to current chunk
                else
                {
                    if (currentChunk.Length > 0) currentChunk.Append("\r\n\r\n");
                    currentChunk.Append(section);
                }
            }
            
            if (currentChunk.Length >= minChunkSize)
            {
                chunks.Add(currentChunk.ToString().Trim());
            }
            else if (currentChunk.Length > 0 && chunks.Count > 0)
            {
                chunks[chunks.Count - 1] += "\r\n\r\n" + currentChunk.ToString().Trim();
            }
            else if (currentChunk.Length > 0)
            {
                chunks.Add(currentChunk.ToString().Trim());
            }
            
            _logger.LogInformation("Section-based chunking created {ChunkCount} chunks. Average size: {AvgSize} chars", 
                chunks.Count, chunks.Any() ? chunks.Average(c => c.Length) : 0);
            
            return chunks;
        }
        
        // Strategy 2: Fall back to paragraph-based splitting if section splitting didn't work
        _logger.LogInformation("Section-based splitting didn't work well, falling back to paragraph-based chunking");
        
        var paragraphSeparators = new[] { "\r\n\r\n", "\n\n", "\r\n\n", "\n\r\n" };
        List<string> paragraphs = new List<string>();
        
        foreach (var separator in paragraphSeparators)
        {
            paragraphs = text.Split(new[] { separator }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();
            
            if (paragraphs.Count > 2)
            {
                _logger.LogDebug("Found {ParagraphCount} paragraphs using separator", paragraphs.Count);
                break;
            }
        }
        
        if (paragraphs.Count > 2)
        {
            var currentChunk = new StringBuilder();
            
            foreach (var paragraph in paragraphs)
            {
                if (paragraph.Length > maxChunkSize)
                {
                    if (currentChunk.Length >= minChunkSize)
                    {
                        chunks.Add(currentChunk.ToString().Trim());
                        currentChunk.Clear();
                    }
                    chunks.Add(paragraph.Trim());
                }
                else if (currentChunk.Length + paragraph.Length + 2 > maxChunkSize && currentChunk.Length >= minChunkSize)
                {
                    chunks.Add(currentChunk.ToString().Trim());
                    currentChunk.Clear();
                    currentChunk.Append(paragraph);
                }
                else
                {
                    if (currentChunk.Length > 0) currentChunk.Append("\r\n\r\n");
                    currentChunk.Append(paragraph);
                }
            }
            
            if (currentChunk.Length >= minChunkSize)
            {
                chunks.Add(currentChunk.ToString().Trim());
            }
            else if (currentChunk.Length > 0 && chunks.Count > 0)
            {
                chunks[chunks.Count - 1] += "\r\n\r\n" + currentChunk.ToString().Trim();
            }
            else if (currentChunk.Length > 0)
            {
                chunks.Add(currentChunk.ToString().Trim());
            }
            
            _logger.LogInformation("Paragraph-based chunking created {ChunkCount} chunks. Average size: {AvgSize} chars", 
                chunks.Count, chunks.Any() ? chunks.Average(c => c.Length) : 0);
            
            return chunks;
        }
        
        // Strategy 3: Last resort - split by fixed size
        _logger.LogWarning("No good paragraph structure found, using fixed-size chunking");
        for (int i = 0; i < text.Length; i += maxChunkSize)
        {
            var chunkSize = Math.Min(maxChunkSize, text.Length - i);
            chunks.Add(text.Substring(i, chunkSize).Trim());
        }
        
        _logger.LogInformation("Fixed-size chunking created {ChunkCount} chunks", chunks.Count);
        return chunks;
    }

    private async Task<List<DocumentChunk>> ChunkTextWithAIAsync(string text, Guid documentId)
    {
        var chunks = new List<DocumentChunk>();
        var semanticChunks = await CreateSemanticChunksAsync(text);
        
        int chunkIndex = 0;
        int currentPosition = 0;
        
        foreach (var semanticChunk in semanticChunks)
        {
            var chunkType = await ClassifyChunkTypeAsync(semanticChunk);
            
            // Extract section information if available
            var sectionInfo = ExtractSectionInfo(semanticChunk);
            
            // Build metadata dictionary with useful information
            var metadata = new Dictionary<string, object>
            {
                ["chunkType"] = chunkType.ToString(),
                ["charCount"] = semanticChunk.Length,
                ["createdAt"] = DateTime.UtcNow.ToString("O"),
                ["processingMethod"] = "ai_classification"
            };
            
            // Add section information if detected
            if (sectionInfo.HasValue)
            {
                metadata["sectionNumber"] = sectionInfo.Value.Number;
                metadata["sectionTitle"] = sectionInfo.Value.Title;
                metadata["hasSectionNumber"] = true;
            }
            else
            {
                metadata["hasSectionNumber"] = false;
            }
            
            // Add word count for analytics
            var wordCount = semanticChunk.Split(new[] { ' ', '\n', '\r', '\t' }, 
                StringSplitOptions.RemoveEmptyEntries).Length;
            metadata["wordCount"] = wordCount;
            
            // Add first few words as preview
            var preview = semanticChunk.Length > 50 
                ? semanticChunk.Substring(0, 50).Replace("\n", " ").Replace("\r", " ") + "..."
                : semanticChunk.Replace("\n", " ").Replace("\r", " ");
            metadata["preview"] = preview;
            
            var chunk = new DocumentChunk(
                Guid.NewGuid(),
                documentId,
                semanticChunk,
                chunkIndex++,
                currentPosition,
                currentPosition + semanticChunk.Length,
                chunkType,
                metadata
            );
            
            chunks.Add(chunk);
            currentPosition += semanticChunk.Length;
        }
        
        _logger.LogInformation("Created {ChunkCount} chunks with metadata for document {DocumentId}", 
            chunks.Count, documentId);
        
        return chunks;
    }
    
    private (int Number, string Title)? ExtractSectionInfo(string chunkText)
    {
        // Try to extract section number and title from the beginning of the chunk
        // Pattern: "1. PROJECT SCOPE", "2. TIMELINE AND MILESTONES", etc.
        var sectionPattern = @"^\s*(\d+)\.\s+([A-Z][A-Z\s]+?)(?:\r?\n|$)";
        var match = Regex.Match(chunkText, sectionPattern, RegexOptions.Multiline);
        
        if (match.Success && int.TryParse(match.Groups[1].Value, out var sectionNumber))
        {
            var sectionTitle = match.Groups[2].Value.Trim();
            return (sectionNumber, sectionTitle);
        }
        
        return null;
    }

    private async Task<(Stream Stream, string ContentType)> GetDocumentContentAsync(Guid documentId)
    {
        try
        {
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.Timeout = TimeSpan.FromMinutes(5);

            var documentUploadBaseUrl = _configuration["Services:DocumentUpload"] ?? "https://localhost:7001";
            var url = $"{documentUploadBaseUrl}/api/Documents/{documentId}/content";
            
            _logger.LogInformation("Retrieving document content from: {Url}", url);

            var response = await httpClient.GetAsync(url);
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Failed to retrieve document content. Status: {Status}, Url: {Url}", 
                    response.StatusCode, url);
                    
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    throw new FileNotFoundException($"Document not found: {documentId}");
                }
                
                response.EnsureSuccessStatusCode();
            }

            var contentBytes = await response.Content.ReadAsByteArrayAsync();
            var stream = new MemoryStream(contentBytes);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "text/plain";

            _logger.LogDebug("Successfully retrieved document content. Size: {Size} bytes, ContentType: {ContentType}", 
                contentBytes.Length, contentType);

            return (stream, contentType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving document content for {DocumentId}", documentId);
            throw;
        }
    }

    private static CVMetadata CreateDefaultMetadata()
    {
        return new CVMetadata(
            null, null, null, null,
            new List<string>(),
            new List<string>(),
            new List<string>(),
            new List<WorkExperience>(),
            new List<Education>(),
            new List<string>(),
            null,
            new Dictionary<string, object>()
        );
    }

    public async Task<bool> TestAIConnectionAsync()
    {
        try
        {
            if (_semanticKernel == null)
            {
                _logger.LogWarning("Semantic Kernel is not initialized");
                return false;
            }

            var chatCompletionService = _semanticKernel.Services.GetService(typeof(Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService));
            
            if (chatCompletionService == null)
            {
                _logger.LogWarning("No chat completion service available in kernel");
                return false;
            }

            var testPrompt = "Reply with just the word 'OK' to confirm you are working.";
            
            _logger.LogInformation("Testing AI connection with prompt: {Prompt}", testPrompt);
            
            #pragma warning disable SKEXP0001
            var chatService = (Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService)chatCompletionService;
            var chatHistory = new Microsoft.SemanticKernel.ChatCompletion.ChatHistory();
            chatHistory.AddUserMessage(testPrompt);
            
            // Configure execution settings
            var executionSettings = new Microsoft.SemanticKernel.PromptExecutionSettings
            {
                ExtensionData = new Dictionary<string, object>
                {
                    ["temperature"] = 0.1
                }
            };
            
            var chatResults = await chatService.GetChatMessageContentsAsync(
                chatHistory,
                executionSettings: executionSettings,
                kernel: _semanticKernel);
            var result = chatResults?.LastOrDefault()?.Content?.Trim();
            #pragma warning restore SKEXP0001
            
            _logger.LogInformation("AI connection test result: {Result}", result);
            return !string.IsNullOrEmpty(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI connection test failed with error: {ErrorMessage}", ex.Message);
            
            if (ex.Message.Contains("404") && ex.Message.Contains("NOT_FOUND"))
            {
                _logger.LogError("Google Gemini API returned 404 - this usually means the model name is incorrect or not available. Current model: {Model}", 
                    _configuration["AI:Gemini:Model"]);
            }
            
            return false;
        }
    }
}

public static class StringExtensions
{
    public static string ToTitleCase(this string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(input.ToLower());
    }
}