<# : PowerShell/Batch hybrid script, normalizes code file line endings from LF/mixed to CR-LF
@echo off & pushd "%~dp0" & setlocal & set __args=%* & %SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe -NoProfile -Command Invoke-Expression ('. { ' + (Get-Content -LiteralPath ""%~f0"" -Raw) + ' }' + $env:__args) & popd & exit /b %ERRORLEVEL%
#>

$extensions = @(
	"*.cmd",
	"*.cs",
	"*.csproj",
	"*.md",
	"*.sln"
)

foreach ($pattern in $extensions) {
	Get-ChildItem -Path $Path -Filter $pattern -File -Recurse | ForEach-Object {
		$original = [System.IO.File]::ReadAllText($_.FullName)
		$normalized = $original -replace "`r", "" -replace "`n", "`r`n"
		if ($normalized -ne $original) {
			[System.IO.File]::WriteAllText($_.FullName, $normalized)
			$relativePath = Resolve-Path -Relative $_.FullName
			Write-Host "Normalized: $relativePath"
		}
	}
}
Start-Sleep -Seconds 2
