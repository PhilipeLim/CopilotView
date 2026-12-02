<#
  Downloads the latest Bing "photo of the day" images (landscapes, cities, nature, chosen by Bing's editors) into a
  folder, for the lock-screen page of the panel. Personal wallpaper use only: the pictures are not ours, so they are
  kept out of the repository. Run it by hand or from Task Scheduler once a day.

  .\get-bing-wallpapers.ps1 -Folder E:\ProjetosCode\CopilotView-dev\wallpapers
#>
param(
  [string]$Folder = (Join-Path $PSScriptRoot 'wallpapers'),
  [int]$Count = 8,          # Bing keeps about the last 8 days
  [int]$Keep = 24,          # pictures kept in the folder; older ones are removed
  [string]$Market = 'pt-BR'
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Folder | Out-Null
$api = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=$Count&mkt=$Market"
$images = (Invoke-RestMethod $api -TimeoutSec 20).images
$new = 0
foreach ($i in $images) {
  $title = ($i.title -replace '[^\p{L}\p{N}]+', '-').Trim('-')
  if ($title.Length -gt 40) { $title = $title.Substring(0, 40) }
  $file = Join-Path $Folder ("bing-{0}-{1}.jpg" -f $i.startdate, $title)
  if (Test-Path $file) { continue }
  Invoke-WebRequest ("https://www.bing.com" + $i.urlbase + "_1920x1080.jpg") -OutFile $file -TimeoutSec 60
  $new++
  "baixada: $(Split-Path $file -Leaf)  ($([math]::Round((Get-Item $file).Length / 1KB)) KB)  $($i.copyright)"
}
# keep the newest $Keep files
Get-ChildItem $Folder -Filter 'bing-*.jpg' | Sort-Object Name -Descending | Select-Object -Skip $Keep | Remove-Item -Force
"{0} nova(s); {1} foto(s) na pasta" -f $new, (Get-ChildItem $Folder -Filter 'bing-*.jpg').Count
