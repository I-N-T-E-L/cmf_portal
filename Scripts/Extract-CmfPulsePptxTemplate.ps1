param(
    [Parameter(Mandatory = $true)]
    [string]$SourcePath
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sourceFullPath = (Resolve-Path -LiteralPath $SourcePath).Path
if (-not $sourceFullPath.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The source deck must be inside the portal workspace.'
}
if ([IO.Path]::GetExtension($sourceFullPath) -ine '.pptx') { throw 'The template must be a .pptx file.' }
Add-Type -Path (Join-Path $root 'bin\DocumentFormat.OpenXml.dll')
Add-Type -AssemblyName WindowsBase
$outputDirectory = Join-Path $root 'App_Data\ask-cmf-pulse\ppt-template'
[IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
$activeTemplates = @(Get-ChildItem -LiteralPath $outputDirectory -Filter '*.pptx' -File | Where-Object { -not $_.Name.StartsWith('~$', [StringComparison]::Ordinal) })
if ($activeTemplates.Count -gt 1) { throw 'Keep exactly one .pptx in the Ask CMF Pulse template folder before installing a replacement.' }
$outputPath = if ($activeTemplates.Count -eq 1) { $activeTemplates[0].FullName } else { Join-Path $outputDirectory 'template.pptx' }
$source = $null
try {
    $source = [DocumentFormat.OpenXml.Packaging.PresentationDocument]::Open($sourceFullPath, $false)
    if ($null -eq $source.PresentationPart -or $null -eq $source.PresentationPart.Presentation.SlideIdList) { throw 'The template has no presentation slides.' }
    $sourceSlides = @($source.PresentationPart.Presentation.SlideIdList.ChildElements)
    if ($sourceSlides.Count -lt 2) { throw 'The template needs at least two slides: cover first, content second.' }
    for ($index = 0; $index -lt 2; $index++) {
        $sourceSlide = $source.PresentationPart.GetPartById($sourceSlides[$index].RelationshipId)
        if ($null -eq $sourceSlide.SlideLayoutPart) { throw 'Both template slides must have a PowerPoint layout.' }
    }
} finally {
    if ($source) { $source.Dispose() }
}
if (-not $sourceFullPath.Equals($outputPath, [StringComparison]::OrdinalIgnoreCase)) {
    $stagedPath = Join-Path $outputDirectory ([Guid]::NewGuid().ToString('N') + '.tmp')
    $backupPath = Join-Path $outputDirectory ([Guid]::NewGuid().ToString('N') + '.bak')
    try {
        [IO.File]::Copy($sourceFullPath, $stagedPath)
        if ([IO.File]::Exists($outputPath)) {
            [IO.File]::Replace($stagedPath, $outputPath, $backupPath)
            [IO.File]::Delete($backupPath)
        }
        else { [IO.File]::Move($stagedPath, $outputPath) }
    } finally {
        if ([IO.File]::Exists($stagedPath)) { [IO.File]::Delete($stagedPath) }
    }
}
Write-Output "Ask CMF Pulse template ready: $outputPath"