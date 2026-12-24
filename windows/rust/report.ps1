# For the workflow of the Rust version: what a step has found, for anyone. The log of a step is shown only to a signed-in
# user, the summary and the notices to everyone. A step may write 10 notices, each at most 4 KB, and a whole job 50: what comes
# after those is lost without a word, so the long logs are shown only when something has failed.

# Exit codes are checked by hand: a program that fails must still get its output shown.
$PSNativeCommandUseErrorActionPreference = $false

function Escape([string] $text) { $text.Replace('%', '%25').Replace("`r", '%0D').Replace("`n", '%0A') }

function Notices([string] $title, [string] $text, [int] $most = 10) {
  $part = 1
  for ($start = 0; $start -lt $text.Length -and $part -le $most; $start += 3500) {
    $chunk = $text.Substring($start, [Math]::Min(3500, $text.Length - $start))
    Write-Output "::notice title=${title} ${part}::$(Escape $chunk)"
    $part++
  }
}

function Show([string] $title, $lines, [int] $most = 2) {
  $text = ($lines | Out-String).TrimEnd()
  Add-Content $env:GITHUB_STEP_SUMMARY "### $title`n`n``````text`n$text`n```````n"
  Notices $title $text $most
}

# Runs a program and shows the end of its output when it fails.
function Must([string] $title, [scriptblock] $command) {
  $lines = @(& $command 2>&1 | ForEach-Object { "$_" })
  $code = $LASTEXITCODE
  $lines
  if ($code -ne 0) {
    # Without what says nothing, and without the ends of very long lines.
    $lines = $lines | Where-Object { $_ -notmatch '^\s*$|^test .* ok$|^\s+(Running|Compiling|Downloaded|Doc-tests) ' } |
      ForEach-Object { if ($_.Length -gt 400) { $_.Substring(0, 400) + ' …' } else { $_ } }
    $text = ($lines | Select-Object -Last 80 | Out-String).TrimEnd()
    $text = $text.Substring([Math]::Max(0, $text.Length - 3500))
    Write-Output "::error title=${title}::$(Escape $text)"
    exit $code
  }
}

# The same part of several screens next to each other as one JPEG in the notices, small enough for them.
function Picture([string] $title, [string[]] $files, [int] $left, [int] $top, [int] $width, [int] $height, [double] $scale = 1, [int] $most = 6) {
  Add-Type -AssemblyName System.Drawing
  $files = @($files | Where-Object { $_ -and (Test-Path $_) })
  if ($files.Count -eq 0) { "no screens for $title"; return }
  $wide = [int] ($width * $scale)
  $high = [int] ($height * $scale)
  $sheet = [Drawing.Bitmap]::new($wide * $files.Count, $high)
  $graphics = [Drawing.Graphics]::FromImage($sheet)
  if ($scale -ne 1) { $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic }
  for ($index = 0; $index -lt $files.Count; $index++) {
    $screen = [Drawing.Bitmap]::new($files[$index])
    $from = [Drawing.Rectangle]::new($left, $top, $width, $height)
    $graphics.DrawImage($screen, [Drawing.Rectangle]::new($wide * $index, 0, $wide, $high), $from, [Drawing.GraphicsUnit]::Pixel)
    $screen.Dispose()
  }
  $codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
  foreach ($quality in 85, 70, 55, 40, 25) {
    $settings = [Drawing.Imaging.EncoderParameters]::new(1)
    $settings.Param[0] = [Drawing.Imaging.EncoderParameter]::new([Drawing.Imaging.Encoder]::Quality, [long] $quality)
    $memory = [IO.MemoryStream]::new()
    $sheet.Save($memory, $codec, $settings)
    if ($memory.Length -le $most * 2900) { break }
  }
  $text = [Convert]::ToBase64String($memory.ToArray())
  "${title}: $($files.Count) screens, $($memory.Length) bytes at quality $quality"
  for ($part = 1; ($part - 1) * 3900 -lt $text.Length -and $part -le $most; $part++) {
    $start = ($part - 1) * 3900
    Write-Output "::notice title=${title} ${part}::$($text.Substring($start, [Math]::Min(3900, $text.Length - $start)))"
  }
}
