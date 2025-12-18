Write-Host "Renaming project to CVReviewSystem..." -ForegroundColor Green

# Rename folders
$folders = @("AppHost","ServiceDefaults","DocumentUpload","DocumentParser","EmbeddingService","VectorService","QueryService","AIAgent","Shared","MCPDemo")
foreach ($f in $folders) {
    $old = "ContractProcessingSystem.$f"
    $new = "CVReviewSystem.$f"
    if (Test-Path $old) { 
        Rename-Item $old $new -Force
        Write-Host "Renamed: $old"
    }
}

# Update solution file
$sln = Get-Content "CVReviewSystem.sln" -Raw
$sln = $sln -replace "ContractProcessingSystem","CVReviewSystem"
Set-Content "CVReviewSystem.sln" $sln

# Rename csproj files and update content
Get-ChildItem -Recurse -Filter "*.csproj" | ForEach-Object {
    $content = Get-Content $_.FullName -Raw
    $content = $content -replace "ContractProcessingSystem","CVReviewSystem"
    Set-Content $_.FullName $content -NoNewline
    if ($_.Name -like "ContractProcessingSystem*") {
        $newName = $_.Name -replace "ContractProcessingSystem","CVReviewSystem"
        Rename-Item $_.FullName (Join-Path $_.Directory $newName) -Force
    }
}

# Update all CS files
Get-ChildItem -Recurse -Filter "*.cs" | Where-Object { $_.Name -notlike "*.g.cs" } | ForEach-Object {
    $content = Get-Content $_.FullName -Raw
    if ($content -match "ContractProcessingSystem") {
        $content = $content -replace "ContractProcessingSystem","CVReviewSystem"
        Set-Content $_.FullName $content -NoNewline
    }
}

# Update appsettings
Get-ChildItem -Recurse -Filter "appsettings*.json" | ForEach-Object {
    $content = Get-Content $_.FullName -Raw
    if ($content -match "ContractProcessingSystem") {
        $content = $content -replace "ContractProcessingSystem","CVReviewSystem"
        Set-Content $_.FullName $content -NoNewline
    }
}

Write-Host "Done! Renamed to CVReviewSystem" -ForegroundColor Green
