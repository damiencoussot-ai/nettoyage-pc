; ============================================================
;  Velox (anciennement Nettoyage PC) - installateur Windows (NSIS)
;  /DV5 : installateur de la version 5 (programme .NET 10 autonome). Depuis la 5.36, le programme s'appelle Velox.exe et
;  s'installe dans Program Files\Velox. Une installation d'avant (NettoyagePC.exe, dans Program Files\Nettoyage PC) reste
;  intacte jusqu'à ce que la nouvelle ait passé son contrôle de démarrage, puis elle est retirée. Mêmes réglages, même Premium.
; ============================================================
Unicode true
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
!include "WinVer.nsh"

!define NOM        "Velox"
; ancien nom : dossier de Program Files, programme, raccourcis et tâches d'une installation d'avant, à reprendre puis à retirer
!define ANCIEN_NOM "Nettoyage PC"
!define ANCIEN_EXE "NettoyagePC.exe"
!ifndef VERSION
  !define VERSION "4.6"
!endif
!ifndef VERSION4
  !define VERSION4 "4.6.0.0"
!endif
!define EDITEUR    "Damien"
; (nom interne de la clé, jamais affiché : les versions déjà installées et winget la cherchent sous ce nom)
!define CLE_DESINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\NettoyagePC"
!define CLE_RUN "Software\Microsoft\Windows\CurrentVersion\Run"
; 0 : première installation ; 1 : Velox.exe remplacé (l'ancien va dans « precedente ») ; 2 : passage depuis NettoyagePC.exe
Var Precedente
; dossier d'avant (Program Files\Nettoyage PC), et programme à lancer à la fin
Var AncienDossier
Var ALancer
Var MoteurArrete
; 1 : Velox a déjà été lancé par la case « Lancer » de la dernière page (pas de second lancement)
Var DejaLance

Name "${NOM} ${VERSION}"
OutFile "Velox-Setup-${VERSION}.exe"
InstallDir "$PROGRAMFILES64\${NOM}"
InstallDirRegKey HKLM "${CLE_DESINST}" "InstallLocation"
RequestExecutionLevel admin
BrandingText "${NOM} ${VERSION}"

VIProductVersion "${VERSION4}"
VIAddVersionKey /LANG=1036 "ProductName" "${NOM}"
VIAddVersionKey /LANG=1036 "FileDescription" "Installation de ${NOM}"
VIAddVersionKey /LANG=1036 "CompanyName" "${EDITEUR}"
VIAddVersionKey /LANG=1036 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "LegalCopyright" "${EDITEUR}"

; --- Apparence
!define MUI_ICON "Velox.ico"
!define MUI_UNICON "Velox.ico"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "bandeau.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "bandeau.bmp"
!define MUI_WELCOMEFINISHPAGE_BITMAP "panneau.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "panneau.bmp"
!define MUI_ABORTWARNING

!define MUI_WELCOMEPAGE_TITLE "Installation de ${NOM} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Nettoyage, optimisation, sécurité, disques et mémoire vive pour Windows 10 et 11.$\r$\n$\r$\nTes documents ne sont jamais supprimés, et un point de restauration est créé avant les opérations importantes.$\r$\n$\r$\nSi une version précédente est installée, ton historique, tes réglages et l'entretien automatique sont conservés.$\r$\n$\r$\nClique sur Suivant pour continuer."
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Lancer ${NOM} maintenant"
!define MUI_FINISHPAGE_RUN_FUNCTION LancerAppli
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\LISEZMOI.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Afficher le mode d'emploi"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED

!insertmacro MUI_PAGE_WELCOME
!define MUI_LICENSEPAGE_TEXT_BOTTOM "Clique sur « J'accepte » pour accepter le contrat de licence et continuer l'installation."
!insertmacro MUI_PAGE_LICENSE "legal\LICENCE.txt"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "French"

; --- Vérifications avant l'installation
Function .onInit
    ${IfNot} ${RunningX64}
        MessageBox MB_ICONSTOP "${NOM} nécessite une version 64 bits de Windows 10 ou 11."
        Abort
    ${EndIf}
    ; .NET 10 ne tourne pas sur les deux premières versions de Windows 10 (2015) : il faut la 1607 (build 14393) ou plus récent
    ${IfNot} ${AtLeastWin10}
    ${OrIfNot} ${AtLeastBuild} 14393
        MessageBox MB_ICONSTOP "${NOM} est conçu pour Windows 10 (version 1607 ou plus récente) et Windows 11.$\r$\nCe système est trop ancien : lance Windows Update, puis réessaie."
        Abort
    ${EndIf}
    SetRegView 64
    ; installation d'avant le changement de nom : elle passe dans le dossier Velox
    StrCpy $AncienDossier "$PROGRAMFILES64\${ANCIEN_NOM}"
    ${If} $INSTDIR == $AncienDossier
        StrCpy $INSTDIR "$PROGRAMFILES64\${NOM}"
    ${EndIf}
!ifndef V5
    ; .NET Framework 4.8 (présent dans Windows 10 1903 et plus récent, et dans Windows 11)
    ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
    ${If} $0 < 528040
        MessageBox MB_YESNO|MB_ICONEXCLAMATION "${NOM} a besoin de .NET Framework 4.8, qui manque sur ce PC (Windows pas à jour ?).$\r$\n$\r$\nOuvrir la page de téléchargement de Microsoft ?" /SD IDNO IDNO +2
            ExecShell "open" "https://dotnet.microsoft.com/download/dotnet-framework/net48"
        Abort
    ${EndIf}
!endif
    ; (version 5 : le programme contient tout ce qu'il lui faut, rien à installer en plus)
FunctionEnd

; Mise à jour silencieuse (/S, lancée depuis l'application) : Velox est relancé à la fin, avec les droits normaux
Function .onInstSuccess
    ; Windows rafraîchit les icônes (nouveau logo) du menu Démarrer, du Bureau et de la barre des tâches :
    ; sans cela, il garde l'ancienne image en cache
    ${DisableX64FSRedirection}
    IfFileExists "$SYSDIR\ie4uinit.exe" 0 +2
        ExecWait '"$SYSDIR\ie4uinit.exe" -show'
    ${EnableX64FSRedirection}
    System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0x1000, p 0, p 0)'
    ${If} $DejaLance == 1
        ; déjà lancé par la case « Lancer » : un second lancement ouvrait un deuxième processus pour rien au démarrage
    ${ElseIf} ${Silent}
        Exec '"$WINDIR\explorer.exe" "$ALancer"'
    ${ElseIf} $MoteurArrete == 1
        ; « Pas boostés » était allumé (sans son moteur, le son n'arrive plus au casque), ou Velox était ouvert et
        ; l'installation l'a fermé : Velox est relancé tout de suite, même si la case « Lancer » est décochée.
        Exec '"$WINDIR\explorer.exe" "$ALancer"'
    ${EndIf}
FunctionEnd

; Installation arrêtée en route (disque plein, annulation) : Velox, fermé ou privé de son moteur de son, est relancé
Function .onInstFailed
    ${If} $ALancer != ""
    ${AndIf} ${FileExists} "$ALancer"
        ${If} ${Silent}
        ${OrIf} $MoteurArrete == 1
            Exec '"$WINDIR\explorer.exe" "$ALancer"'
        ${EndIf}
    ${EndIf}
FunctionEnd

Function LancerAppli
    ; lancé par l'Explorateur : l'application démarre avec les droits normaux, pas ceux de l'installateur
    Exec '"$WINDIR\explorer.exe" "$ALancer"'
    StrCpy $DejaLance 1
FunctionEnd

; $6 = 1 si le programme $5 est encore ouvert
Function EstOuvert
    StrCpy $6 0
    IfFileExists "$5" 0 libre
    ClearErrors
    FileOpen $0 "$5" a
    IfErrors 0 +3
        StrCpy $6 1
        Goto libre
    FileClose $0
    libre:
    ClearErrors
FunctionEnd

; Attend que Velox soit fermé (mise à jour lancée depuis l'application) avant de remplacer le programme
Function AttendreFermeture
    ; le gardien Premium (icône près de l'horloge) est prié de se fermer : il garde le programme ouvert
    System::Call 'kernel32::OpenEventW(i 0x0002, i 0, w "Local\NettoyagePC-Gardien-Arret") p .r2'
    ${If} $2 P<> 0
        System::Call 'kernel32::SetEvent(p r2)'
        System::Call 'kernel32::CloseHandle(p r2)'
        Sleep 1500
    ${EndIf}
    ; la planète en fond d'écran (processus à part) garde aussi le programme ouvert : arrêtée par son signal,
    ; Velox la relance à son lancement si elle est activée
    System::Call 'kernel32::OpenEventW(i 0x0002, i 0, w "Local\NettoyagePC-Planete-Arret") p .r2'
    ${If} $2 P<> 0
        System::Call 'kernel32::SetEvent(p r2)'
        System::Call 'kernel32::CloseHandle(p r2)'
        Sleep 1500
    ${EndIf}
    ; le moteur « Pas boostés » (processus à part, sans fenêtre) garde aussi le programme ouvert : il est arrêté, sans
    ; toucher à ses réglages. Velox le relance à son lancement, juste après l'installation.
    StrCpy $MoteurArrete 0
    System::Call 'kernel32::OpenMutexW(i 0x00100000, i 0, w "Local\VeloxMoteurSon") p .r3'
    ${If} $3 P<> 0
        System::Call 'kernel32::CloseHandle(p r3)'
        StrCpy $MoteurArrete 1
        System::Call 'kernel32::OpenEventW(i 0x0002, i 0, w "Local\VeloxMoteurSon-Arret") p .r2'
        ${If} $2 P<> 0
            System::Call 'kernel32::SetEvent(p r2)'
            System::Call 'kernel32::CloseHandle(p r2)'
            Sleep 1500
        ${EndIf}
        ; moteur d'une version d'avant la 5.20 (sans signal d'arrêt) : seul ce processus est arrêté, pas la fenêtre de Velox
        System::Call 'kernel32::OpenMutexW(i 0x00100000, i 0, w "Local\VeloxMoteurSon") p .r3'
        ${If} $3 P<> 0
            System::Call 'kernel32::CloseHandle(p r3)'
            nsExec::Exec '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand RwBlAHQALQBDAGkAbQBJAG4AcwB0AGEAbgBjAGUAIABXAGkAbgAzADIAXwBQAHIAbwBjAGUAcwBzACAALQBGAGkAbAB0AGUAcgAgACIATgBhAG0AZQA9ACcATgBlAHQAdABvAHkAYQBnAGUAUABDAC4AZQB4AGUAJwAiACAAfAAgAFcAaABlAHIAZQAtAE8AYgBqAGUAYwB0ACAAewAgACQAXwAuAEMAbwBtAG0AYQBuAGQATABpAG4AZQAgAC0AbABpAGsAZQAgACcAKgAtAC0AbQBvAHQAZQB1AHIALQBzAG8AbgAqACcAIAB9ACAAfAAgAEYAbwByAEUAYQBjAGgALQBPAGIAagBlAGMAdAAgAHsAIABTAHQAbwBwAC0AUAByAG8AYwBlAHMAcwAgAC0ASQBkACAAJABfAC4AUAByAG8AYwBlAHMAcwBJAGQAIAAtAEYAbwByAGMAZQAgAC0ARQByAHIAbwByAEEAYwB0AGkAbwBuACAAUwBpAGwAZQBuAHQAbAB5AEMAbwBuAHQAaQBuAHUAZQAgAH0A'
            Pop $0
            Sleep 1000
        ${EndIf}
    ${EndIf}
    StrCpy $1 0
    StrCpy $4 0
    boucle:
        StrCpy $5 "$INSTDIR\Velox.exe"
        Call EstOuvert
        StrCmp $6 1 occupe
        StrCpy $5 "$INSTDIR\${ANCIEN_EXE}"
        Call EstOuvert
        StrCmp $6 1 occupe
        StrCpy $5 "$AncienDossier\${ANCIEN_EXE}"
        Call EstOuvert
        StrCmp $6 1 occupe
        Goto fini
    occupe:
        ; installation lancée à la main alors que Velox est ouvert (fenêtre, icône près de l'horloge, outil en cours) :
        ; plutôt que d'attendre ou de demander de le fermer, l'installateur le ferme lui-même (une seule fois, après avoir
        ; prévenu), installe, puis le relance à la fin. Ses réglages sont déjà enregistrés : rien n'est perdu.
        ${IfNot} ${Silent}
        ${AndIf} $4 == 0
            StrCpy $4 1
            MessageBox MB_OKCANCEL|MB_ICONINFORMATION "${NOM} est ouvert.$\r$\n$\r$\nClique sur OK : l'installation le ferme, installe la mise à jour, puis le relance à la fin." IDOK fermer
            Abort
        fermer:
            nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM Velox.exe /IM ${ANCIEN_EXE}'
            Pop $0
            StrCpy $MoteurArrete 1
            Sleep 1500
            StrCpy $1 0
            Goto boucle
        ${EndIf}
        IntOp $1 $1 + 1
        IntCmp $1 40 trop 0 trop
        Sleep 500
        Goto boucle
    trop:
        ${If} ${Silent}
            nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM Velox.exe /IM ${ANCIEN_EXE}'
            Pop $0
            Sleep 1500
            Goto fini
        ${EndIf}
        ; toujours bloqué après la fermeture (rare : antivirus qui analyse le fichier, autre session Windows) : nouvel essai
        nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM Velox.exe /IM ${ANCIEN_EXE}'
        Pop $0
        MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "${NOM} n'a pas pu être fermé (un antivirus analyse peut-être le fichier, ou Velox est ouvert dans une autre session Windows).$\r$\n$\r$\nAttends quelques secondes, puis clique sur Réessayer." IDRETRY recommencer
        Abort
    recommencer:
        StrCpy $1 0
        Goto boucle
    fini:
FunctionEnd

; Une entrée du démarrage de Windows déjà en place vise le nouveau programme (Velox les revérifie à son ouverture)
!macro MajDemarrage VALEUR OPTION
    ReadRegStr $0 HKCU "${CLE_RUN}" "${VALEUR}"
    ${If} $0 != ""
        WriteRegStr HKCU "${CLE_RUN}" "${VALEUR}" '"$INSTDIR\Velox.exe" ${OPTION}'
    ${EndIf}
!macroend

; Après le contrôle de la nouvelle version : l'installation d'avant le changement de nom (Nettoyage PC -> Velox) est retirée
Function RetirerAncienne
    !insertmacro MajDemarrage "NettoyagePC-Gardien" "--gardien"
    !insertmacro MajDemarrage "Velox Gardien" "--gardien"
    !insertmacro MajDemarrage "Velox Planete" "--planete"
    !insertmacro MajDemarrage "Velox Demarrage differe" "--demarrage-differe"

    ; même dossier (choisi à la main) : versions 3 (PowerShell) à 5.35
    Delete /REBOOTOK "$INSTDIR\${ANCIEN_EXE}"
    Delete "$INSTDIR\NettoyagePC.ico"
    Delete "$INSTDIR\NettoyagePC.ps1"
    Delete "$INSTDIR\nettoyage-pc-complet.ps1"
    RMDir /r "$INSTDIR\modules"
    RMDir /r "$INSTDIR\cache"

    ${If} ${FileExists} "$AncienDossier\*.*"
        ; outils téléchargés (PresentMon, Equalizer APO) et installateur de VB-Cable, le seul moyen de retirer ce pilote :
        ; déplacés d'abord, et l'ancien dossier d'outils n'est effacé que si la copie est complète
        ${If} ${FileExists} "$AncienDossier\outils\*.*"
            CreateDirectory "$PROGRAMFILES64\${NOM}"
            ClearErrors
            ${IfNot} ${FileExists} "$PROGRAMFILES64\${NOM}\outils\*.*"
                Rename "$AncienDossier\outils" "$PROGRAMFILES64\${NOM}\outils"
            ${EndIf}
            ${If} ${FileExists} "$AncienDossier\outils\*.*"
                CreateDirectory "$PROGRAMFILES64\${NOM}\outils"
                ClearErrors
                CopyFiles /SILENT "$AncienDossier\outils\*.*" "$PROGRAMFILES64\${NOM}\outils"
                ${IfNot} ${Errors}
                    RMDir /r /REBOOTOK "$AncienDossier\outils"
                ${EndIf}
            ${EndIf}
        ${EndIf}
        Delete /REBOOTOK "$AncienDossier\${ANCIEN_EXE}"
        Delete "$AncienDossier\NettoyagePC.ico"
        Delete "$AncienDossier\NettoyagePC.ps1"
        Delete "$AncienDossier\nettoyage-pc-complet.ps1"
        Delete "$AncienDossier\Velox.ico"
        Delete "$AncienDossier\LISEZMOI.txt"
        Delete "$AncienDossier\mise-a-jour.json"
        Delete "$AncienDossier\Desinstaller.exe"
        RMDir /r "$AncienDossier\modules"
        RMDir /r "$AncienDossier\cache"
        RMDir /r "$AncienDossier\precedente"
        RMDir /r "$AncienDossier\legal"
        ; mise à jour lancée depuis Velox : cet installateur tourne depuis « maj », Windows l'efface au prochain démarrage
        RMDir /r /REBOOTOK "$AncienDossier\maj"
        RMDir /REBOOTOK "$AncienDossier"
    ${EndIf}
    ; un reste à effacer n'est pas une raison de demander un redémarrage
    SetRebootFlag false
    ClearErrors
FunctionEnd

; Déplace $8 vers $9 (même disque). Un antivirus peut tenir le fichier quelques secondes : plusieurs essais. $6 = 0 si c'est fait
Function Deplacer
    StrCpy $6 0
    ${Do}
        ClearErrors
        Rename "$8" "$9"
        ${IfNot} ${Errors}
            StrCpy $6 0
            ${ExitDo}
        ${EndIf}
        IntOp $6 $6 + 1
        Sleep 500
    ${LoopUntil} $6 >= 20
    ClearErrors
FunctionEnd

; La nouvelle version n'est pas installée : elle est retirée, celle en place n'a pas changé
Function GarderAncienne
    SetOutPath "$TEMP"   ; (le dossier courant ne peut pas être retiré)
    Sleep 500
    RMDir /r "$INSTDIR\nouvelle"
    RMDir "$INSTDIR\precedente"
    RMDir "$INSTDIR"     ; seulement s'il est vide : créé pour cette installation
    ClearErrors
FunctionEnd

; --- Sections
Section "${NOM} (obligatoire)" SecPrincipal
    SectionIn RO
    SetShellVarContext all
    SetOutPath "$INSTDIR"
    ; version en place, relancée si la nouvelle n'est pas installée. Une installation d'avant le changement de nom reste
    ; complète : elle est retirée plus bas, une fois la nouvelle en place.
    StrCpy $Precedente 0
    StrCpy $ALancer "$INSTDIR\Velox.exe"
    ${If} ${FileExists} "$INSTDIR\Velox.exe"
        StrCpy $Precedente 1
    ${ElseIf} ${FileExists} "$INSTDIR\${ANCIEN_EXE}"
        StrCpy $Precedente 2
        StrCpy $ALancer "$INSTDIR\${ANCIEN_EXE}"
    ${ElseIf} ${FileExists} "$AncienDossier\${ANCIEN_EXE}"
        StrCpy $Precedente 2
        StrCpy $ALancer "$AncienDossier\${ANCIEN_EXE}"
    ${EndIf}
    Call AttendreFermeture

    ; --- La nouvelle version est d'abord posée à part (dossier « nouvelle ») et contrôlée là : fenêtre et pages créées sans
    ; être affichées. La version en place n'est pas touchée avant la fin de ce contrôle : programme abîmé, bloqué par
    ; l'antivirus ou coupure de courant, il reste toujours un Velox qui marche.
    RMDir /r "$INSTDIR\nouvelle"
    SetOutPath "$INSTDIR\nouvelle"
    File "Velox.exe"
    SetOutPath "$INSTDIR"
    ; $0 : code du programme, « error » s'il n'a pas pu être lancé, « timeout » s'il ne répond plus (il s'arrête seul à 2 min)
    nsExec::Exec /TIMEOUT=180000 '"$INSTDIR\nouvelle\Velox.exe" --autocontrole'
    Pop $0
    ${If} $0 != 0
        ${If} $Precedente != 0
            Call GarderAncienne
            MessageBox MB_ICONEXCLAMATION "La nouvelle version de ${NOM} n'a pas passé son contrôle de démarrage (code $0) : ta version actuelle reste en place, rien n'est perdu.$\r$\n$\r$\nDétails : %LOCALAPPDATA%\NettoyagePC\demarrage.log" /SD IDOK
            SetErrorLevel 2
            Goto fin
        ${Else}
            MessageBox MB_ICONEXCLAMATION "${NOM} est installé, mais son contrôle de démarrage a signalé un problème (code $0).$\r$\nS'il ne s'ouvre pas, envoie le fichier %LOCALAPPDATA%\NettoyagePC\demarrage.log à la personne qui t'aide." /SD IDOK
        ${EndIf}
    ${EndIf}

    ; --- Échange : l'ancien programme va dans « precedente », le nouveau prend sa place (deux changements de nom)
    ${If} $Precedente == 1
        RMDir /r "$INSTDIR\precedente"
        CreateDirectory "$INSTDIR\precedente"
        StrCpy $8 "$INSTDIR\Velox.exe"
        StrCpy $9 "$INSTDIR\precedente\Velox.exe"
        Call Deplacer
    ${EndIf}
    ${If} $6 == 0
    ${OrIf} $Precedente != 1
        StrCpy $8 "$INSTDIR\nouvelle\Velox.exe"
        StrCpy $9 "$INSTDIR\Velox.exe"
        Call Deplacer
        ${If} $6 != 0
        ${AndIf} $Precedente == 1
            Rename "$INSTDIR\precedente\Velox.exe" "$INSTDIR\Velox.exe"
        ${EndIf}
    ${EndIf}
    ${If} $6 != 0
        Call GarderAncienne
        MessageBox MB_ICONEXCLAMATION "Le programme n'a pas pu être remplacé (un antivirus l'analyse peut-être) : ta version actuelle de ${NOM} reste en place. Réessaie dans quelques minutes." /SD IDOK
        SetErrorLevel 2
        Goto fin
    ${EndIf}
    RMDir /r "$INSTDIR\nouvelle"
    StrCpy $ALancer "$INSTDIR\Velox.exe"

    ; nouveau nom de fichier pour l'icône Velox : Windows garde en cache l'image d'un fichier par son chemin,
    ; un nouveau fichier oblige les raccourcis à montrer le nouveau logo
    File "Velox.ico"
    File "LISEZMOI.txt"
    File "mise-a-jour.json"
    SetOutPath "$INSTDIR\legal"
    File "legal\LICENCE.txt"
    File "legal\CONDITIONS-DE-VENTE.txt"
    File "legal\CONFIDENTIALITE.txt"
    File "legal\MENTIONS-LEGALES.txt"
    SetOutPath "$INSTDIR"

    Call RetirerAncienne
    WriteUninstaller "$INSTDIR\Desinstaller.exe"

    ; Menu Démarrer
    CreateShortcut "$SMPROGRAMS\${NOM}.lnk" "$INSTDIR\Velox.exe" "" "$INSTDIR\Velox.ico" 0 SW_SHOWNORMAL "" "Nettoyage, optimisation et sécurité du PC"
    Delete "$SMPROGRAMS\${NOM} (mode limité).lnk"
    ; Changement de nom (Nettoyage PC -> Velox) : les anciens raccourcis sont remplacés par des raccourcis « Velox »
    Delete "$SMPROGRAMS\${ANCIEN_NOM}.lnk"
    Delete "$SMPROGRAMS\${ANCIEN_NOM} (mode limité).lnk"
    IfFileExists "$DESKTOP\${ANCIEN_NOM}.lnk" 0 +3
        Delete "$DESKTOP\${ANCIEN_NOM}.lnk"
        CreateShortcut "$DESKTOP\${NOM}.lnk" "$INSTDIR\Velox.exe" "" "$INSTDIR\Velox.ico" 0 SW_SHOWNORMAL "" "Nettoyage, optimisation et sécurité du PC"
    ; raccourci « Velox » déjà sur le Bureau : il visait NettoyagePC.exe
    IfFileExists "$DESKTOP\${NOM}.lnk" 0 +2
        CreateShortcut "$DESKTOP\${NOM}.lnk" "$INSTDIR\Velox.exe" "" "$INSTDIR\Velox.ico" 0 SW_SHOWNORMAL "" "Nettoyage, optimisation et sécurité du PC"
    SetShellVarContext current
    IfFileExists "$DESKTOP\${NOM}.lnk" 0 +2
        CreateShortcut "$DESKTOP\${NOM}.lnk" "$INSTDIR\Velox.exe" "" "$INSTDIR\Velox.ico" 0 SW_SHOWNORMAL "" "Nettoyage, optimisation et sécurité du PC"
    IfFileExists "$DESKTOP\${ANCIEN_NOM}.lnk" 0 +3
        Delete "$DESKTOP\${ANCIEN_NOM}.lnk"
        CreateShortcut "$DESKTOP\${NOM}.lnk" "$INSTDIR\Velox.exe" "" "$INSTDIR\Velox.ico" 0 SW_SHOWNORMAL "" "Nettoyage, optimisation et sécurité du PC"
    SetShellVarContext all

    ; Paramètres > Applications installées
    WriteRegStr HKLM "${CLE_DESINST}" "DisplayName" "${NOM}"
    WriteRegStr HKLM "${CLE_DESINST}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKLM "${CLE_DESINST}" "Publisher" "${EDITEUR}"
    WriteRegStr HKLM "${CLE_DESINST}" "DisplayIcon" "$INSTDIR\Velox.ico"
    WriteRegStr HKLM "${CLE_DESINST}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKLM "${CLE_DESINST}" "UninstallString" '"$INSTDIR\Desinstaller.exe"'
    WriteRegStr HKLM "${CLE_DESINST}" "QuietUninstallString" '"$INSTDIR\Desinstaller.exe" /S'
    WriteRegDWORD HKLM "${CLE_DESINST}" "NoModify" 1
    WriteRegDWORD HKLM "${CLE_DESINST}" "NoRepair" 1
!ifdef V5
    WriteRegDWORD HKLM "${CLE_DESINST}" "EstimatedSize" 48000
!else
    WriteRegDWORD HKLM "${CLE_DESINST}" "EstimatedSize" 1200
!endif

    ; Si l'entretien automatique existait (version 3 ou 4), ses tâches sont recréées pour le nouveau programme
    nsExec::Exec '"$SYSDIR\schtasks.exe" /Query /TN "Nettoyage PC - hebdomadaire"'
    Pop $0
    nsExec::Exec '"$SYSDIR\schtasks.exe" /Query /TN "Nettoyage PC hebdomadaire"'
    Pop $1
    nsExec::Exec '"$SYSDIR\schtasks.exe" /Query /TN "Velox - hebdomadaire"'
    Pop $2
    ${If} $0 == 0
    ${OrIf} $1 == 0
    ${OrIf} $2 == 0
        nsExec::ExecToLog '"$INSTDIR\Velox.exe" --moteur --planifier'
        Pop $0
    ${EndIf}
    ; mises à jour automatiques des applications (Premium) : tâche à part, qui visait aussi l'ancien programme
    nsExec::Exec '"$SYSDIR\schtasks.exe" /Query /TN "Velox - applications (Premium)"'
    Pop $0
    nsExec::Exec '"$SYSDIR\schtasks.exe" /Query /TN "Nettoyage PC - applications (Premium)"'
    Pop $1
    ${If} $0 == 0
    ${OrIf} $1 == 0
        nsExec::ExecToLog '"$INSTDIR\Velox.exe" --moteur --planifier-apps'
        Pop $0
    ${EndIf}
    fin:
SectionEnd

Section "Raccourci sur le Bureau" SecBureau
    SetShellVarContext all
    ; (retour à une version d'avant : Velox.exe n'est plus là, son raccourci d'origine reste en place)
    ${If} ${FileExists} "$INSTDIR\Velox.exe"
        CreateShortcut "$DESKTOP\${NOM}.lnk" "$INSTDIR\Velox.exe" "" "$INSTDIR\Velox.ico" 0 SW_SHOWNORMAL "" "Nettoyage, optimisation et sécurité du PC"
    ${EndIf}
SectionEnd

LangString DESC_Principal ${LANG_FRENCH} "Le logiciel (interface, moteur et entretien automatique), l'entrée du menu Démarrer et la désinstallation."
LangString DESC_Bureau ${LANG_FRENCH} "Ajoute l'icône Velox sur le Bureau."
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SecPrincipal} $(DESC_Principal)
    !insertmacro MUI_DESCRIPTION_TEXT ${SecBureau} $(DESC_Bureau)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; --- Désinstallation
Function un.onInit
    SetRegView 64
FunctionEnd

Section "Uninstall"
    SetShellVarContext all
    ; Retire l'entretien automatique (tâches planifiées, sous leur nom actuel ou d'avant)
    IfFileExists "$INSTDIR\Velox.exe" 0 +3
        nsExec::ExecToLog '"$INSTDIR\Velox.exe" --moteur --deplanifier --deplanifier-apps'
        Pop $0
    nsExec::ExecToLog '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -Command "Get-ScheduledTask -TaskName ''Nettoyage PC*'',''Velox - *'' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$$false"'
    Pop $0

    ; Audio : retire le fichier de l'égaliseur (MW_optimizer.txt) et sa ligne Include du dossier d'Equalizer APO
    ; (le reste de config.txt n'est pas touché ; sans Equalizer APO, rien n'est fait), et coupe l'égaliseur de
    ; Voicemeeter si Velox l'avait allumé. Rend aussi à Windows les programmes « Lancer plus tard » et termine le mode jeu
    ${If} ${FileExists} "$INSTDIR\Velox.exe"
        nsExec::ExecToLog '"$INSTDIR\Velox.exe" --retirer-audio-jeu'
        Pop $0
    ${EndIf}

    ; Arrête le gardien Premium et retire son lancement automatique
    System::Call 'kernel32::OpenEventW(i 0x0002, i 0, w "Local\NettoyagePC-Gardien-Arret") p .r2'
    ${If} $2 P<> 0
        System::Call 'kernel32::SetEvent(p r2)'
        System::Call 'kernel32::CloseHandle(p r2)'
        Sleep 1500
    ${EndIf}
    DeleteRegValue HKCU "${CLE_RUN}" "Velox Gardien"
    DeleteRegValue HKCU "${CLE_RUN}" "NettoyagePC-Gardien"
    DeleteRegValue HKCU "${CLE_RUN}" "Velox Demarrage differe"

    ; Arrête la planète en fond d'écran et retire son lancement automatique (Windows remet son propre fond)
    System::Call 'kernel32::OpenEventW(i 0x0002, i 0, w "Local\NettoyagePC-Planete-Arret") p .r2'
    ${If} $2 P<> 0
        System::Call 'kernel32::SetEvent(p r2)'
        System::Call 'kernel32::CloseHandle(p r2)'
        Sleep 1500
    ${EndIf}
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Velox Planete"

    ; Moteur « Pas boostés » (processus à part, sans fenêtre) : arrêté par son signal, puis tout Velox encore ouvert est
    ; fermé. Sans cela, le programme restait sur le disque si le moteur mettait plus de 1,5 s à s'arrêter.
    System::Call 'kernel32::OpenEventW(i 0x0002, i 0, w "Local\VeloxMoteurSon-Arret") p .r2'
    ${If} $2 P<> 0
        System::Call 'kernel32::SetEvent(p r2)'
        System::Call 'kernel32::CloseHandle(p r2)'
        Sleep 1500
    ${EndIf}
    nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM Velox.exe /IM ${ANCIEN_EXE}'
    Pop $0
    Sleep 500

    ; VB-Cable (pilote de son de VB-Audio, installé par Velox pour « Pas boostés ») n'a pas de désinstalleur dans
    ; Paramètres : on le retire avec son installateur, gardé dans outils\vbcable. Sans ce dossier, plus moyen de l'enlever.
    StrCpy $5 "$PROGRAMFILES64\${NOM}\outils\vbcable"
    StrCpy $6 ""
    IfFileExists "$5\VBCABLE_Setup_x64.exe" 0 +2
        StrCpy $6 "$5\VBCABLE_Setup_x64.exe"
    IfFileExists "$5\VBCABLE_Setup_ARM64.exe" 0 +2
        StrCpy $6 "$5\VBCABLE_Setup_ARM64.exe"
    ${If} $6 != ""
        MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Velox avait installé VB-Cable (pilote de son gratuit de VB-Audio) pour « Pas boostés ».$\r$\n$\r$\nLe retirer aussi ? La fenêtre de VB-Audio va s'ouvrir : clique sur « Remove Driver », puis redémarre le PC.$\r$\n$\r$\nSi tu le gardes, son installateur reste dans $5 pour pouvoir le retirer plus tard." /SD IDNO IDNO garderCable
            ExecWait '"$6"'
            RMDir /r "$5"
        garderCable:
    ${EndIf}

    Delete "$SMPROGRAMS\${NOM}.lnk"
    Delete "$SMPROGRAMS\${NOM} (mode limité).lnk"
    Delete "$DESKTOP\${NOM}.lnk"
    SetShellVarContext current
    Delete "$DESKTOP\${NOM}.lnk"
    Delete "$DESKTOP\${ANCIEN_NOM}.lnk"
    SetShellVarContext all
    Delete "$SMPROGRAMS\${ANCIEN_NOM}.lnk"
    Delete "$DESKTOP\${ANCIEN_NOM}.lnk"
    SetShellVarContext current

    Delete "$INSTDIR\Velox.exe"
    Delete "$INSTDIR\Velox.ico"
    Delete "$INSTDIR\LISEZMOI.txt"
    Delete "$INSTDIR\mise-a-jour.json"
    RMDir /r "$INSTDIR\maj"
    RMDir /r "$INSTDIR\precedente"
    RMDir /r "$INSTDIR\nouvelle"
    RMDir /r "$INSTDIR\legal"
    ; outils téléchargés au premier usage (PresentMon pour la Preuve en FPS, installateur d'Equalizer APO) ; le dossier
    ; vbcable est gardé s'il est encore là (VB-Cable gardé : c'est avec lui qu'on le retire)
    Delete "$INSTDIR\outils\*.*"
    RMDir /r "$INSTDIR\outils\mesures"
    RMDir "$INSTDIR\outils"
    Delete "$INSTDIR\Desinstaller.exe"
    RMDir "$INSTDIR"

    DeleteRegKey HKLM "${CLE_DESINST}"

    ; Fichiers de « Velox te parle » (plus de 300 Mo, téléchargés), extraits du son du réglage automatique et morts gardées
    ; pour « Réécouter ma mort » (jusqu'à 10 enregistrements) : inutiles sans Velox
    RMDir /r "$LOCALAPPDATA\NettoyagePC\voix"
    RMDir /r "$LOCALAPPDATA\NettoyagePC\extraits-son"
    RMDir /r "$LOCALAPPDATA\NettoyagePC\morts"

    ; Journaux : supprimés seulement si l'utilisateur le demande (parametres.json : c'est bien le dossier de Velox)
    StrCpy $5 "$DOCUMENTS\Velox"
    ${IfNot} ${FileExists} "$5\parametres.json"
        StrCpy $5 "$DOCUMENTS\NettoyagePC"
    ${EndIf}
    IfFileExists "$5\*.*" 0 fin
        MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Supprimer aussi les journaux et rapports de Velox ?$\r$\n($5)" /SD IDNO IDNO fin
        RMDir /r "$5"
    fin:
SectionEnd
