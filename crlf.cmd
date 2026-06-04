<# : PowerShell/Batch hybrid script, normalizes code file line endings from LF/mixed to CR-LF
@echo off & pushd "%~dp0" & setlocal & set __args=%* & %SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe -NoProfile -Command Invoke-Expression ('. { ' + (Get-Content -LiteralPath ""%~f0"" -Raw) + ' }' + $env:__args) & popd & exit /b %ERRORLEVEL%
#>

Write-Host "Normalizing code file line endings from LF/mixed to CR-LF"
Write-Host ""

$extensions = @(
	"*.cmd",
	"*.cs",
	"*.csproj",
	"*.md",
	"*.sln"
)

$total = 0
$modified = 0

foreach ($pattern in $extensions) {
	Get-ChildItem -Path $Path -Filter $pattern -File -Recurse | ForEach-Object {
		$total++
		$original = [System.IO.File]::ReadAllText($_.FullName)
		$normalized = $original -replace "`r", "" -replace "`n", "`r`n"
		if ($normalized -ne $original) {
			[System.IO.File]::WriteAllText($_.FullName, $normalized)
			$relativePath = Resolve-Path -Relative $_.FullName
			Write-Host "Normalized: $relativePath"
			$modified++
		}
	}
}

if ($modified -gt 0) {
	Write-Host ""
}
Write-Host "Found $total files, modified $modified files"
Start-Sleep -Seconds 2
