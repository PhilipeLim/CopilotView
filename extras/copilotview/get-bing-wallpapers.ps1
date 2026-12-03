<#
  Downloads landscape photos into a folder, for the lock-screen page of the panel (and any Photo frame):
   - Bing "photo of the day" (about the last 8 days, picked by Bing's editors), and
   - random Featured pictures of landscapes from Wikimedia Commons (thousands of them; a few new ones each run).
  Personal wallpaper use only: the pictures are not ours, so they are kept out of the repository. Each run adds the new
  ones and removes the oldest beyond -Keep. Run it by hand (or from a scheduler, if you choose to set one up).

  .\get-bing-wallpapers.ps1 -Folder E:\ProjetosCode\CopilotView-dev\wallpapers
  .\get-bing-wallpapers.ps1 -Commons 60     # a first big batch
#>
param(
  [string]$Folder = (Join-Path $PSScriptRoot 'wallpapers'),
  [int]$Count = 8,          # Bing keeps about the last 8 days
  [int]$Commons = 12,       # new random landscapes from Wikimedia Commons per run (0 = none)
  [int]$Keep = 200,         # pictures kept in the folder; older ones are removed
  [string]$Market = 'pt-BR'
)
$ErrorActionPreference = 'Stop'
$ua = @{ 'User-Agent' = 'CopilotViewWallpapers/1.0 (personal wallpaper script)' }
New-Item -ItemType Directory -Force $Folder | Out-Null
$new = 0

# ---- Bing
try {
  $api = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=$Count&mkt=$Market"
  foreach ($i in (Invoke-RestMethod $api -TimeoutSec 20).images) {
    $title = ($i.title -replace '[^\p{L}\p{N}]+', '-').Trim('-')
    if ($title.Length -gt 40) { $title = $title.Substring(0, 40) }
    $file = Join-Path $Folder ("bing-{0}-{1}.jpg" -f $i.startdate, $title)
    if (Test-Path $file) { continue }
    Invoke-WebRequest ("https://www.bing.com" + $i.urlbase + "_1920x1080.jpg") -OutFile $file -TimeoutSec 60
    $new++
    "bing:    $(Split-Path $file -Leaf)  $($i.copyright)"
  }
} catch { "bing: $($_.Exception.Message)" }

# ---- Wikimedia Commons: Featured pictures of landscapes (scaled to 1920 px wide by Commons itself)
if ($Commons -gt 0) {
  try {
    $titles = @(); $cont = $null
    do {
      $u = 'https://commons.wikimedia.org/w/api.php?action=query&list=categorymembers&cmtitle=Category:Featured_pictures_of_landscapes&cmtype=file&cmlimit=500&format=json' + $(if ($cont) { "&cmcontinue=$([uri]::EscapeDataString($cont))" })
      $r = Invoke-RestMethod $u -Headers $ua -TimeoutSec 30
      $titles += $r.query.categorymembers.title
      $cont = $r.continue.cmcontinue
    } while ($cont)
    $done = 0
    foreach ($t in ($titles | Where-Object { $_ -match '\.jpe?g$' } | Sort-Object { Get-Random })) {
      if ($done -ge $Commons) { break }
      $name = ($t -replace '^File:', '' -replace '\.jpe?g$', '' -replace '[^\p{L}\p{N}]+', '-').Trim('-')
      if ($name.Length -gt 50) { $name = $name.Substring(0, 50) }
      if (Get-ChildItem $Folder -Filter "commons-*-$name.jpg" -ErrorAction SilentlyContinue) { continue }
      $info = (Invoke-RestMethod ('https://commons.wikimedia.org/w/api.php?action=query&prop=imageinfo&iiprop=url|size&iiurlwidth=1920&format=json&titles=' + [uri]::EscapeDataString($t)) -Headers $ua -TimeoutSec 30).query.pages.PSObject.Properties.Value.imageinfo
      if (-not $info -or $info[0].width -lt 1600 -or $info[0].width -lt $info[0].height) { continue }   # wide pictures only
      $file = Join-Path $Folder ("commons-{0}-{1}.jpg" -f (Get-Date -Format yyyyMMdd), $name)
      try { Invoke-WebRequest $info[0].thumburl -OutFile $file -Headers $ua -TimeoutSec 90 } catch { Remove-Item $file -ErrorAction SilentlyContinue; continue }
      $new++; $done++
      "commons: $(Split-Path $file -Leaf)  ($([math]::Round((Get-Item $file).Length / 1KB)) KB)"
      Start-Sleep -Seconds 4            # be gentle with Wikimedia (it answers 429 to fast clients)
    }
  } catch { "commons: $($_.Exception.Message) (Wikimedia limits requests; run again later, it continues where it stopped)" }
}

# keep the newest $Keep files (by when they were downloaded)
Get-ChildItem $Folder -Include 'bing-*.jpg', 'commons-*.jpg' -Recurse | Sort-Object LastWriteTime -Descending | Select-Object -Skip $Keep | Remove-Item -Force
"{0} nova(s); {1} foto(s) na pasta" -f $new, (Get-ChildItem $Folder -Filter '*.jpg').Count
