# Essai réel du nettoyage de Velox, à lancer seulement sur une machine jetable (Windows de GitHub Actions) : pose de faux
# caches et de faux fichiers personnels, lance le moteur, puis vérifie ce qui est parti et ce qui est resté.
# Usage : essai-nettoyage.ps1 -Exe chemin\NettoyagePC.exe [-Profond] (nettoyage profond : beaucoup plus long)
param([Parameter(Mandatory)][string]$Exe, [switch]$Profond)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Seulement sur GitHub Actions : ce script pose et efface de faux fichiers dans le profil.' }

$la = $env:LOCALAPPDATA; $ad = $env:APPDATA; $pr = $env:USERPROFILE; $temp = Join-Path $la 'Temp'
$dl = Join-Path $pr 'Downloads'; $doc = [Environment]::GetFolderPath('MyDocuments'); $mo = 1MB
$attendus = [System.Collections.Generic.List[object]]::new()

function Poser([string]$nom, [string]$chemin, [bool]$doitPartir, [int]$jours = 10, [int]$taille = 1MB) {
  New-Item -ItemType Directory -Force (Split-Path $chemin) | Out-Null
  [IO.File]::WriteAllBytes($chemin, [byte[]]::new($taille))
  $d = (Get-Date).AddDays(-$jours)
  (Get-Item -Force $chemin).CreationTime = $d; (Get-Item -Force $chemin).LastWriteTime = $d
  $attendus.Add([pscustomobject]@{ Nom = $nom; Chemin = $chemin; DoitPartir = $doitPartir })
}

# --- doit partir
Poser 'Temp ancien' "$temp\essai-velox\sous\ancien.tmp" $true
Poser 'Temp ancien, lecture seule' "$temp\essai-velox\lecture-seule.tmp" $true
(Get-Item "$temp\essai-velox\lecture-seule.tmp").IsReadOnly = $true
Poser 'Plantages' "$la\CrashDumps\jeu.dmp" $true 1
Poser 'Rapports d''erreurs' "$la\Microsoft\Windows\WER\ReportArchive\a\r.wer" $true 1
foreach ($n in @(@('Chrome', "$la\Google\Chrome\User Data"), @('Edge', "$la\Microsoft\Edge\User Data"), @('Brave', "$la\BraveSoftware\Brave-Browser\User Data"))) {
  Poser "$($n[0]) cache" "$($n[1])\Default\Cache\Cache_Data\f_0001" $true 0
  Poser "$($n[0]) profil 2, code" "$($n[1])\Profile 1\Code Cache\js\f_0001" $true 0
}
Poser 'Firefox cache' "$la\Mozilla\Firefox\Profiles\abc.default-release\cache2\entries\F1" $true 0
Poser 'Opera GX cache' "$la\Opera Software\Opera GX Stable\Cache\Cache_Data\f" $true 0
Poser 'Discord cache' "$ad\discord\Cache\Cache_Data\f_0001" $true 0
Poser 'Spotify cache' "$la\Spotify\Data\aa\f.file" $true 0
Poser 'Steam cache web' "$la\Steam\htmlcache\Cache\Cache_Data\f" $true 0
Poser 'Epic cache web' "$la\EpicGamesLauncher\Saved\webcache_4430\f" $true 0

# --- doit rester (les shaders : sans eux, les jeux recalculent tout et saccadent)
Poser 'Shaders DirectX' "$la\D3DSCache\x\c.val" $false 5
Poser 'Shaders NVIDIA (ancien emplacement)' "$la\NVIDIA\DXCache\c.nvph" $false 5
Poser 'Shaders NVIDIA (emplacement actuel)' "$pr\AppData\LocalLow\NVIDIA\PerDriverVersion\DXCache\c.nvph" $false 5
Poser 'Shaders AMD' "$la\AMD\DxcCache\c.bin" $false 5
Poser 'Temp récent' "$temp\essai-velox\recent.tmp" $false 0
Poser 'Document' "$doc\important.docx" $false 900
Poser 'Photo' "$pr\Pictures\photo.jpg" $false 900
Poser 'Chrome cookies' "$la\Google\Chrome\User Data\Default\Network\Cookies" $false 100
Poser 'Chrome mots de passe' "$la\Google\Chrome\User Data\Default\Login Data" $false 100
Poser 'Chrome favoris' "$la\Google\Chrome\User Data\Default\Bookmarks" $false 100
Poser 'Chrome historique' "$la\Google\Chrome\User Data\Default\History" $false 100
Poser 'Firefox mots de passe' "$ad\Mozilla\Firefox\Profiles\abc.default-release\logins.json" $false 100
Poser 'Discord session' "$ad\discord\Local Storage\leveldb\000003.log" $false 100
Poser 'Sauvegarde de jeu' "$la\MonJeu\Saved\SaveGames\slot1.sav" $false 900
Poser 'Téléchargement récent' "$dl\recent.zip" $false 5
Poser 'Fichier hors Temp visé par une jonction' "C:\precieux\garder.txt" $false 900
New-Item -ItemType Junction -Path "$temp\essai-velox\lien" -Target 'C:\precieux' | Out-Null
Poser 'Temp ancien mais ouvert' "$temp\essai-velox\ouvert.tmp" $false
$verrou = [IO.File]::Open("$temp\essai-velox\ouvert.tmp", 'Open', 'Read', 'None')

# --- emplacements actuels de caches connus : pour savoir si Velox les oublie (pas un échec)
$oublis = [System.Collections.Generic.List[object]]::new()
$avantOublis = $attendus.Count
Poser 'Steam cache web (profil Default)' "$la\Steam\htmlcache\Default\Cache\Cache_Data\f" $true 0
Poser 'Teams nouveau (WV2Profile_tfw)' "$la\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\WV2Profile_tfw\Cache\Cache_Data\f" $true 0
while ($attendus.Count -gt $avantOublis) { $oublis.Add($attendus[$avantOublis]); $attendus.RemoveAt($avantOublis) }

# --- téléchargement ancien : rangé, pas supprimé ; Corbeille : intacte
Poser 'ancien' "$dl\ancien.zip" $true 200; $attendus.RemoveAt($attendus.Count - 1)
Add-Type -AssemblyName Microsoft.VisualBasic
[IO.File]::WriteAllText('C:\precieux\jete.txt', 'x')
[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile('C:\precieux\jete.txt', 'OnlyErrorDialogs', 'SendToRecycleBin')
function Corbeille { (New-Object -ComObject Shell.Application).Namespace(10).Items().Count }
$corbeilleAvant = Corbeille

function Moteur([string[]]$options, [string]$titre) {
  $debut = Get-Date
  # pas de « -Wait » : il attendrait aussi les programmes de Windows lancés par le moteur, sans rien dire
  $p = Start-Process $Exe -ArgumentList (@('--moteur') + $options) -PassThru
  [void]$p.Handle   # sans cela, ExitCode reste vide
  while (-not $p.WaitForExit(60000)) {
    $m = [int]((Get-Date) - $debut).TotalMinutes
    $etape = Get-ChildItem "$doc\NettoyagePC\journal_*.txt" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1 | Get-Content -Encoding utf8 -Tail 1
    $actifs = Get-Process dism, dismhost, cleanmgr, TiWorker -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name) $([int]$_.CPU) s" }
    Write-Host "$m min | $etape | $($actifs -join ', ')"
    if ($m -ge 40) { $p.Kill(); Write-Host "ÉCHEC  $titre : pas fini après $m min"; $script:echecs++; return }
  }
  $j = Get-ChildItem "$doc\NettoyagePC\journal_*.txt" | Sort-Object LastWriteTime | Select-Object -Last 1
  Write-Host "`n===== $titre : code $($p.ExitCode), $([int]((Get-Date) - $debut).TotalSeconds) s =====" 
  $t = Get-Content $j -Encoding utf8; $t | ForEach-Object { Write-Host $_ }
  if ($p.ExitCode -ne 0) { throw "Le moteur a échoué ($titre)" }
  return ($t | Where-Object { $_ -match '^\s+TOTAL' })
}

$echecs = 0
function Verifier([bool]$ok, [string]$quoi) { if ($ok) { Write-Host "OK     $quoi" } else { Write-Host "ÉCHEC  $quoi"; $script:echecs++ } }

$tSimu = Moteur @('--simulation') 'Simulation'
Write-Host "`n===== Après la simulation ====="
Verifier (-not ($attendus | Where-Object { -not (Test-Path $_.Chemin) })) 'la simulation n''a rien supprimé'
Verifier (Test-Path "$dl\ancien.zip") 'la simulation n''a rien déplacé'

$tReel = Moteur @() 'Nettoyage rapide'
Write-Host "`n===== Après le nettoyage rapide ====="
foreach ($a in $attendus) { Verifier ((Test-Path $a.Chemin) -ne $a.DoitPartir) ($a.Nom + $(if ($a.DoitPartir) { ' : supprimé' } else { ' : gardé' })) }
Verifier (-not (Test-Path "$dl\ancien.zip") -and (Test-Path "$dl\_A_verifier\ancien.zip")) 'ancien téléchargement rangé dans _A_verifier, pas supprimé'
Verifier ((Corbeille) -eq $corbeilleAvant) "Corbeille intacte ($corbeilleAvant élément)"
Write-Host "Simulation : $tSimu`nRéel       : $tReel"
foreach ($o in $oublis) { Write-Host ("{0}  {1}" -f $(if (Test-Path $o.Chemin) { 'OUBLIÉ' } else { 'NETTOYÉ' }), $o.Nom) }

if ($Profond) {
  [void](Moteur @('--profond') 'Nettoyage profond')
  Write-Host "`n===== Après le nettoyage profond ====="
  foreach ($a in $attendus | Where-Object { -not $_.DoitPartir }) { Verifier (Test-Path $a.Chemin) ($a.Nom + ' : gardé') }
  foreach ($s in 'wuauserv', 'bits') { Write-Host "service $s : $((Get-Service $s).Status)" }
}
$verrou.Dispose()
if ($echecs) { throw "$echecs vérification(s) en échec" }
