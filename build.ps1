param([switch]$CoreOnly,[switch]$SingleFile)
$ErrorActionPreference='Stop'
if($CoreOnly -and $SingleFile){throw 'Choose either -CoreOnly or -SingleFile.'}
Set-Location -LiteralPath $PSScriptRoot
$fw=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fw 'csc.exe'
$env:TEMP=Join-Path $PSScriptRoot 'build'
$env:TMP=$env:TEMP
foreach($name in @("build","bin")){if(!(Test-Path $name)){New-Item -ItemType Directory -Path $name|Out-Null}}
function Build-Project([string]$target,[string]$file,[string[]]$deps,[string[]]$src){
    & $csc /nologo /codepage:65001 /langversion:5 /warn:4 /warnaserror+ /optimize+ /platform:x64 /target:$target /out:$file @deps @src
    if($LASTEXITCODE){throw "Compile failure: $file"}
    $script:result+="$file | 0 errors 0 warnings"
    Write-Output "$file | 0 errors 0 warnings"
}
$script:result=@()
$common=@('/r:System.Drawing.dll','/r:Microsoft.VisualBasic.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
$core=@("Model.cs","Runtime.cs","LoaderSwitch.cs","Organizer.cs","Archives.cs","Import.cs","Loose.cs","Covers.cs","Textures.cs","Identities.cs","Health.cs","Trace.cs","SplitPacks.cs","UnitySinner.cs","NativeScan.cs","Original.cs","Community.cs","KiliusText.cs","MergeText.cs","ReviewedText.cs","Merge.cs","MergeBank.cs","VoiceAudit.cs","VoiceReader.cs","ContentAudit.cs","NativeImport.cs","OriginalLog.cs","PluginMetadata.cs","ManagedOptions.cs","Scan.cs","Deploy.cs","Catalog.cs","Rules.cs","Control.cs","LoaderModel.cs","Version.cs")
$desktop=@("Ui.cs","RuntimeUi.cs","QuickDialogs.cs","AudioPicker.cs","IdentityView.cs","HealthUi.cs","Desk.cs","Inspector.cs","ContentWindow.cs","Receipts.cs","Stations.cs","Browser.cs","Details.cs","Gesture.cs","Queue.cs","Picker.cs","Capture.cs","LibraryView.cs","Actions.cs","Workspace.cs","Shell.cs","Dossier.cs","Workbench.cs","Panels.cs","Inspection.cs","LoaderUi.cs")
$core+=@("LoaderCheck.cs","StorageRoots.cs","SharedHost.cs","HostAudit.cs")
$desktop+="StorageRecovery.cs"
$catalog='/resource:catalog.json,Lmm.catalog.json'
if(!$SingleFile){
    Copy-Item -Force -Recurse ./adapters ./bin/
    Build-Project library bin/Lmm.Core.dll ($common+@($catalog)) $core
    $common+='/r:bin/Lmm.Core.dll'
    Build-Project exe bin/lmm.exe $common @("Cli.cs","Version.cs")
}
if(!$CoreOnly){
    $ui=$common+@("/r:$fw\WPF\PresentationFramework.dll","/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\WindowsBase.dll","/r:System.Xaml.dll","/r:System.Windows.Forms.dll","/resource:Main.xaml,Lmm.Main.xaml","/win32manifest:ui.manifest","/win32icon:app.ico")
    $ui+=@('/resource:art/brand.png,Lmm.brand.png','/resource:LICENSE,Lmm.LICENSE')
    if($SingleFile){
        New-Item -ItemType Directory -Force -Path bin/single | Out-Null
        $ui+=@('/main:Desktop','/define:SINGLE_FILE',$catalog)
        foreach($adapter in (Get-ChildItem -LiteralPath adapters -File -Filter '*.json' | Sort-Object Name)){
            $ui+="/resource:adapters/$($adapter.Name),Lmm.adapters.$($adapter.Name)"
        }
        Build-Project winexe bin/single/LimbusModManager.exe $ui ($core+$desktop+@("Cli.cs"))
    }else{
        Build-Project winexe bin/LimbusModManager.exe $ui ($desktop+@("Version.cs"))
    }
    $script:result | Set-Content -LiteralPath build/compile.log -Encoding utf8
}
