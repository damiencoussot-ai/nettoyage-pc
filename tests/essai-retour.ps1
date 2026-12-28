# Velox - une mise à jour qui échoue doit toujours laisser un Velox qui marche. Sur un Windows vierge : la version publiée est
# installée, puis un installateur dont le programme est cassé exprès est lancé par-dessus, comme le fait la mise à jour (/S).
# Rien n'est publié. À lancer seulement sur une machine jetable : Velox y est installé et remplacé.
param([Parameter(Mandatory)][ValidateSet('refus', 'plantage', 'abime', 'fige', 'coupure', 'bloque', 'depuis535', 'reussite')][string]$Cas, [string]$Nsi = 'installateur.nsi')
$ErrorActionPreference = 'Stop'
$dossier = "$env:ProgramFiles\Velox"; $exe = "$dossier\Velox.exe"
$cle = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NettoyagePC'
$depuis = if ($Cas -eq 'depuis535') { '5.35' } else { '5.36' }
if ($Cas -eq 'depuis535') { $dossier = "$env:ProgramFiles\Nettoyage PC"; $exe = "$dossier\NettoyagePC.exe" }
function Fermer() { Get-Process Velox, NettoyagePC -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2 }
function Empreinte($f) { if (Test-Path $f) { (Get-FileHash $f).Hash } else { 'absent' } }

# 1. version publiée, en place et qui marche
Invoke-WebRequest "https://github.com/$env:GITHUB_REPOSITORY/releases/download/v$depuis/Velox-Setup-$depuis.exe" -OutFile publiee.exe
Start-Process .\publiee.exe -ArgumentList '/S' -Wait; Fermer
$avant = Empreinte $exe; $lisezmoi = Empreinte "$dossier\LISEZMOI.txt"
if ($avant -eq 'absent') { throw "version $depuis non installée" }

# 2. installateur d'une fausse version 5.99
$corps = switch ($Cas) {
  'plantage' { 'throw new System.InvalidOperationException("cassé exprès");' }
  { $_ -in 'fige', 'coupure' } { 'System.Threading.Thread.Sleep(-1); return 0;' }
  { $_ -in 'reussite', 'bloque' } { 'return 0;' }
  default { 'return 1;' }
}
Set-Content faux.cs "[assembly: System.Reflection.AssemblyFileVersion(`"5.99.0.0`")] static class P { static int Main() { $corps } }" -Encoding utf8
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:Velox.exe faux.cs
if ($LASTEXITCODE -ne 0) { throw 'faux programme non fabriqué' }
if ($Cas -eq 'abime') { $o = [IO.File]::ReadAllBytes("$PWD\Velox.exe"); [IO.File]::WriteAllBytes("$PWD\Velox.exe", $o[0..999]) }
$faux = Empreinte Velox.exe
$mk = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
if (-not (Test-Path $mk)) { choco install nsis -y --no-progress | Out-Null }
if ((Resolve-Path $Nsi).Path -ne "$PWD\installateur.nsi") { Copy-Item $Nsi installateur.nsi -Force }
& $mk /V2 /DV5 /DVERSION=5.99 /DVERSION4=5.99.0.0 installateur.nsi
if ($LASTEXITCODE -ne 0) { throw 'makensis a échoué' }

# 3. mise à jour silencieuse
$verrou = if ($Cas -eq 'bloque') { [IO.File]::Open($exe, 'Open', 'Read', 'Read') }   # un antivirus qui tient le programme
$chrono = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process .\Velox-Setup-5.99.exe -ArgumentList '/S' -PassThru; $null = $p.Handle
$delai = if ($Cas -eq 'coupure') { 15 } else { 300 }
$fini = $p.WaitForExit($delai * 1000)
if (-not $fini) { $p.Kill(); Start-Sleep 1 }
$duree = [int]$chrono.Elapsed.TotalSeconds
Start-Sleep 8
$relance = @(Get-Process Velox, NettoyagePC -ErrorAction SilentlyContinue | Where-Object Path -eq $exe).Count
if ($verrou) { $verrou.Dispose() }
Fermer

# 4. ce qui doit être vrai
$pb = @()
$codeAttendu = if ($Cas -eq 'reussite') { 0 } else { 2 }
if ($Cas -eq 'coupure') { if ($fini) { $pb += "l'installateur n'a pas attendu le contrôle" } }
elseif (-not $fini) { $pb += "installateur bloqué plus de $delai s" }
elseif ($p.ExitCode -ne $codeAttendu) { $pb += "code $($p.ExitCode) au lieu de $codeAttendu" }
$attendu = if ($Cas -eq 'reussite') { $faux } else { $avant }
if ((Empreinte $exe) -ne $attendu) { $pb += "programme en place : $(if ((Empreinte $exe) -eq $faux) { 'celui qui est cassé' } else { 'ni l''ancien ni le nouveau' })" }
$v = (Get-ItemProperty $cle).DisplayVersion; $va = if ($Cas -eq 'reussite') { '5.99' } else { $depuis }
if ($v -ne $va) { $pb += "version notée par Windows : $v" }
if ($Cas -eq 'reussite') {
  if ((Empreinte "$dossier\precedente\Velox.exe") -ne $avant) { $pb += 'version précédente non gardée' }
}
else {
  if ((Empreinte "$dossier\LISEZMOI.txt") -ne $lisezmoi) { $pb += 'LISEZMOI de la version refusée' }
  if ($Cas -ne 'coupure' -and $relance -eq 0) { $pb += "Velox n'a pas été relancé" }
  if ((Empreinte $exe) -eq $avant) { $c = Start-Process $exe -ArgumentList '--autocontrole' -Wait -PassThru; if ($c.ExitCode -ne 0) { $pb += "l'ancienne version ne passe plus son contrôle ($($c.ExitCode))" } }
  if ($Cas -eq 'depuis535' -and (Test-Path "$env:ProgramFiles\Velox")) { $pb += 'dossier de la version refusée resté là' }
}
if ($Cas -ne 'coupure' -and (Test-Path "$dossier\nouvelle")) { $pb += 'dossier « nouvelle » resté là' }
$texte = "$Cas, $duree s : " + $(if ($pb) { 'ÉCHEC, ' + ($pb -join ' ; ') } else { 'correct' })
if ($pb) { Write-Host "::error::$texte"; exit 1 }
Write-Host "::notice::$texte"; exit 0
