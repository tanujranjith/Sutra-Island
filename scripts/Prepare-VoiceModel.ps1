param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts'))
$ErrorActionPreference = 'Stop'
$archive = Join-Path $OutputDirectory 'kokoro-int8.tar.bz2'
$model = Join-Path $OutputDirectory 'kokoro-int8-multi-lang-v1_0'
$expected = '986F8279096A8FEEBA7DEBBB229C9D878CB52CAED46AD53279B2A0557BF121D7'
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
if (-not (Test-Path -LiteralPath $archive) -or (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
    Invoke-WebRequest 'https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/kokoro-int8-multi-lang-v1_0.tar.bz2' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) { throw 'Local voice model archive failed its SHA-256 check.' }
tar -xf $archive -C $OutputDirectory
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $model 'model.int8.onnx'))) { throw 'Could not extract the local voice model.' }
Write-Output "Voice model ready: $model"
