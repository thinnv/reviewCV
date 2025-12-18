# Test Data for CV Review System

This directory contains sample job descriptions and CVs for testing the CV Review System.

## Structure

```
TestData/
├── JobDescriptions/
│   ├── Senior_DotNet_Developer.txt
│   ├── TechLead_DotNet.txt
│   ├── Senior_Frontend_Developer.txt
│   └── FullStack_DotNet_Angular.txt
└── SampleCVs/
    ├── CV_Michael_Anderson_Senior_DotNet.txt
    ├── CV_Sarah_Chen_TechLead.txt
    ├── CV_David_Martinez_Frontend.txt
    ├── CV_Emily_Johnson_FullStack.txt
    └── CV_James_Wilson_Frontend_Mid.txt
```

## Job Descriptions (4 positions)

1. **Senior .NET Developer** - TechCorp Solutions
   - 5+ years experience, C#, ASP.NET Core, Azure, Microservices
   
2. **.NET Tech Lead** - InnovateTech Corp
   - 8+ years experience, Leadership role, Architecture, Azure, Kubernetes
   
3. **Senior Front-End Developer** - DigitalWave Solutions
   - 5+ years experience, React.js, TypeScript, Performance optimization
   
4. **Full Stack Developer** - CloudTech Systems
   - 4+ years experience, .NET Core + Angular, Azure

## Sample CVs (5 candidates)

1. **Michael Anderson** - Senior .NET Developer
   - 7 years experience
   - Best match: Senior .NET Developer position
   - Skills: C#, ASP.NET Core, Azure, Docker, Kubernetes
   
2. **Sarah Chen** - .NET Tech Lead
   - 10 years experience, 4 years in leadership
   - Best match: .NET Tech Lead position
   - Skills: C#, Microservices, Azure, Kubernetes, Team Leadership
   
3. **David Martinez** - Senior Front-End Developer
   - 6 years experience
   - Best match: Senior Front-End Developer position
   - Skills: React.js, TypeScript, Next.js, Performance optimization
   
4. **Emily Johnson** - Full Stack Developer
   - 5 years experience
   - Best match: Full Stack Developer position
   - Skills: .NET Core, React, TypeScript, Azure
   
5. **James Wilson** - Mid-Level Frontend Developer
   - 4 years experience
   - Partial match: Frontend positions (less experienced)
   - Skills: React, JavaScript, Vue.js, Responsive design

## Converting Text Files to PDF

Since the tool cannot directly create PDF files, here are several methods to convert these text CVs to PDF:

### Method 1: Using Microsoft Word / LibreOffice Writer
1. Open the .txt file in Word/Writer
2. Format as needed (adjust fonts, spacing)
3. File → Save As → PDF

### Method 2: Using Online Converters
- [CloudConvert](https://cloudconvert.com/txt-to-pdf)
- [PDF24 Tools](https://tools.pdf24.org/en/txt-to-pdf)
- [Zamzar](https://www.zamzar.com/convert/txt-to-pdf/)

### Method 3: Using PowerShell (Windows)
```powershell
# Navigate to SampleCVs directory
cd TestData\SampleCVs

# Convert using Word COM object (requires Microsoft Word installed)
$word = New-Object -ComObject Word.Application
$word.Visible = $false
Get-ChildItem *.txt | ForEach-Object {
    $doc = $word.Documents.Open($_.FullName)
    $pdfPath = $_.FullName -replace '\.txt$', '.pdf'
    $doc.SaveAs([ref]$pdfPath, [ref]17) # 17 = PDF format
    $doc.Close()
}
$word.Quit()
```

### Method 4: Using Python (with reportlab)
```python
from reportlab.lib.pagesizes import letter
from reportlab.pdfgen import canvas
from reportlab.lib.units import inch
import os

def txt_to_pdf(txt_file, pdf_file):
    c = canvas.Canvas(pdf_file, pagesize=letter)
    width, height = letter
    
    with open(txt_file, 'r', encoding='utf-8') as f:
        lines = f.readlines()
    
    y = height - inch
    for line in lines:
        if y < inch:
            c.showPage()
            y = height - inch
        c.drawString(inch, y, line.strip())
        y -= 14
    
    c.save()

# Convert all CVs
for filename in os.listdir('SampleCVs'):
    if filename.endswith('.txt'):
        txt_path = os.path.join('SampleCVs', filename)
        pdf_path = txt_path.replace('.txt', '.pdf')
        txt_to_pdf(txt_path, pdf_path)
```

### Method 5: Using pandoc (Command Line)
```bash
# Install pandoc first: https://pandoc.org/installing.html
cd TestData/SampleCVs
for file in *.txt; do
    pandoc "$file" -o "${file%.txt}.pdf"
done
```

## Testing Scenarios

### Scenario 1: Perfect Match
- Job: Senior .NET Developer
- CV: Michael Anderson
- Expected: High match score (skills, experience align well)

### Scenario 2: Senior Position Match
- Job: .NET Tech Lead
- CV: Sarah Chen
- Expected: Excellent match (leadership experience, technical expertise)

### Scenario 3: Frontend Specialist
- Job: Senior Front-End Developer
- CV: David Martinez
- Expected: Very good match (React expertise, performance focus)

### Scenario 4: Full Stack Position
- Job: Full Stack Developer (.NET + Angular)
- CV: Emily Johnson
- Expected: Good match (covers both .NET and React, similar to Angular)

### Scenario 5: Experience Gap
- Job: Senior positions
- CV: James Wilson (Mid-level)
- Expected: Moderate match (skills present, but less experience)

## API Testing Examples

### Upload Job Description
```bash
curl -X POST http://localhost:7001/api/Documents/upload \
  -F "file=@JobDescriptions/Senior_DotNet_Developer.txt" \
  -F "documentType=JobDescription"
```

### Upload CV
```bash
curl -X POST http://localhost:7001/api/Documents/upload \
  -F "file=@SampleCVs/CV_Michael_Anderson_Senior_DotNet.txt" \
  -F "documentType=CV"
```

### Query for Matching CVs
```bash
curl -X POST http://localhost:7xxx/api/Query/semantic \
  -H "Content-Type: application/json" \
  -d '{"query": "Senior .NET Developer with Azure and microservices experience", "topK": 5}'
```

## Notes

- All CVs are fictional and created for testing purposes
- Skills and experience levels are designed to test different matching scenarios
- Job descriptions cover common technology stacks in the market
- CVs include various formats and detail levels to test parser robustness
