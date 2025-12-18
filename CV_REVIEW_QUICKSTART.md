# CV Review System - Quick Start Guide

## 🚀 Overview

The CV Review System uses AI-powered vector similarity search to match CVs with Job Descriptions, providing intelligent ranking and skills gap analysis.

## 📋 System Flow

```
1. Upload Job Description → Parse JD → Extract Requirements → Generate Embeddings → Store in Qdrant
2. Upload CVs → Parse CVs → Extract Skills/Experience → Generate Embeddings → Store in Qdrant
3. Query: Match CVs to JD → Vector Search → Calculate Scores → Rank Results
4. View: Matched CVs with scores, matched skills, missing skills, and recommendations
```

## 🎯 Key Features

### **1. CV Upload & Parsing**
- Supports PDF, DOCX, and TXT formats
- Automatically extracts:
  - Candidate name, email, phone
  - Years of experience
  - Technical and soft skills
  - Work history (companies, positions, dates, achievements)
  - Education (degrees, institutions, graduation dates)
  - Certifications

### **2. Job Description Processing**
- Extracts from JD documents:
  - Job title and company
  - Required and preferred skills
  - Experience requirements (min/max years)
  - Education requirements
  - Salary range (if mentioned)
  - Employment type (Full-time, Contract, etc.)

### **3. Intelligent Matching**
The system uses a multi-factor scoring algorithm:

**Overall Score = Weighted Average:**
- 30% - Semantic Similarity (vector embedding distance)
- 40% - Skills Match (required + preferred skills)
- 20% - Experience Match (years of experience vs requirements)
- 10% - Education Match (degree requirements)

### **4. Match Results Include:**
- Overall match score (0-1)
- Individual scores (skills, experience, education)
- List of matched skills
- List of missing required skills
- AI-generated match summary
- Detailed candidate metadata

## 🔧 API Endpoints

### **Upload Documents**

```bash
# Upload CV
POST /api/documents/upload
Content-Type: multipart/form-data
{
  "file": <CV_FILE>,
  "documentType": "CV"
}

# Upload Job Description
POST /api/documents/upload
Content-Type: multipart/form-data
{
  "file": <JD_FILE>,
  "documentType": "JobDescription"
}
```

### **Find Matching CVs**

```bash
POST /api/query/match-cvs
Content-Type: application/json
{
  "jobDescriptionId": "guid-of-jd",
  "maxResults": 20,
  "minScore": 0.6,
  "filters": {
    "minYearsExperience": 5,
    "requiredSkills": ["Python", "AWS"],
    "requiredEducation": ["Bachelor"]
  }
}

Response:
[
  {
    "cvId": "guid",
    "candidateName": "John Doe",
    "overallScore": 0.85,
    "skillsMatchScore": 0.90,
    "experienceMatchScore": 0.85,
    "educationMatchScore": 1.0,
    "matchedSkills": ["Python", "AWS", "Docker", "React"],
    "missingSkills": ["Kubernetes"],
    "matchSummary": "Strong skills match. 8 years experience meets requirements. Education requirements met.",
    "cvMetadata": {
      "email": "john@example.com",
      "phone": "+1-555-1234",
      "yearsOfExperience": 8,
      "skills": ["Python", "AWS", "Docker", "React", "Node.js"],
      ...
    }
  }
]
```

### **Search CVs or JDs**

```bash
POST /api/query/search
Content-Type: application/json
{
  "query": "Senior Python developer with AWS experience",
  "maxResults": 10,
  "minScore": 0.7,
  "documentType": "CV"
}
```

## 📊 Scoring Details

### **Skills Match Score**
- Calculates percentage of required skills found in CV
- Bonus points for preferred skills (up to 20%)
- Examples:
  - 5/5 required skills = 1.0 (100%)
  - 3/5 required skills = 0.6 (60%)
  - 5/5 required + 2/4 preferred = 1.1 (capped at 1.0)

### **Experience Match Score**
- Meets minimum: 1.0 (100%)
- Below minimum: Proportional (e.g., 3 years when 5 required = 0.6)
- Exceeds maximum: 0.9 (slight overqualification penalty)

### **Education Match Score**
- Has matching degree: 1.0
- Has degree but different field: 0.8
- No degree when required: 0.5
- No specific requirements: 0.8 (default)

## 🎨 Example Use Cases

### **Use Case 1: Find Top Candidates**
Upload a JD for "Senior Software Engineer" position, then query for top 10 matches:
```json
{
  "jobDescriptionId": "jd-guid",
  "maxResults": 10,
  "minScore": 0.7
}
```

### **Use Case 2: Filter by Experience**
Find candidates with 5-10 years of experience:
```json
{
  "jobDescriptionId": "jd-guid",
  "maxResults": 20,
  "filters": {
    "minYearsExperience": 5,
    "maxYearsExperience": 10
  }
}
```

### **Use Case 3: Must-Have Skills**
Find only candidates with specific skills:
```json
{
  "jobDescriptionId": "jd-guid",
  "filters": {
    "requiredSkills": ["Python", "AWS", "Docker"]
  }
}
```

## 🔍 Understanding Results

### **High Score (0.8+)**
- Strong match across all criteria
- Few or no missing required skills
- Experience aligns well with requirements
- Ready for interview

### **Medium Score (0.6-0.8)**
- Good potential match
- Some skill gaps that may be trainable
- Experience level acceptable
- Consider for interview with caveats

### **Low Score (<0.6)**
- Significant skill gaps
- Experience may not align
- May not meet core requirements
- Review carefully before proceeding

## 🛠️ Configuration

### **Adjust Matching Weights**
Edit `CVMatchingService.cs` to adjust scoring weights:
```csharp
var overallScore = (semanticScore * 0.3f) +      // Semantic similarity
                  (skillsMatchScore * 0.40f) +    // Skills match
                  (experienceMatchScore * 0.20f) + // Experience match
                  (educationMatchScore * 0.10f);   // Education match
```

### **Minimum Score Threshold**
Default minimum score is 0.6 (60% match). Adjust based on:
- **0.8+** - Only top-tier candidates
- **0.7** - Strong candidates
- **0.6** - Good candidates with some gaps
- **0.5** - Consider all reasonable matches

## 📈 Performance Tips

1. **Upload Job Descriptions First** - Creates the baseline for matching
2. **Batch Upload CVs** - Process multiple CVs at once
3. **Use Filters** - Narrow results with specific requirements
4. **Review Missing Skills** - Focus on which gaps are trainable
5. **Check Match Summary** - Quick assessment before deep dive

## 🔮 Advanced Features

### **Semantic Search**
Find CVs using natural language:
```
"Looking for a senior backend engineer with cloud experience and leadership skills"
```

### **Skills Gap Analysis**
Each result shows:
- What skills match
- What required skills are missing
- What preferred skills are present

### **AI-Enhanced Insights**
The system uses Gemini AI to:
- Generate match summaries
- Provide reasoning for scores
- Suggest interview focus areas

## 📝 Next Steps

1. **Upload Job Descriptions** - Start with your open positions
2. **Upload CVs** - Add your candidate pool
3. **Run Matching** - Find top candidates for each JD
4. **Review Results** - Use scores and summaries to prioritize
5. **Refine Filters** - Adjust criteria based on results

## 💡 Tips for Best Results

- **Write Clear JDs** - Well-structured JDs produce better matches
- **Include Skills Lists** - Explicit skill requirements improve matching
- **Standardize CVs** - Encourage standard CV formats (PDF, DOCX)
- **Review Borderline Candidates** - Scores 0.6-0.7 may have hidden potential
- **Use Multiple Criteria** - Combine score + skills + experience for decisions

---

## 🆘 Troubleshooting

### **No matches found**
- Check minScore (try lowering to 0.5)
- Verify Job Description was parsed correctly
- Ensure CVs have been uploaded and processed

### **Scores seem incorrect**
- Review parsed metadata for accuracy
- Check if AI extracted skills correctly
- Consider adjusting scoring weights

### **Missing skills not accurate**
- Verify JD requirements are clear
- Check CV parsing for skill extraction issues
- Skills must match exactly (case-insensitive)

---

For more details, see the main [README.md](README.md)
