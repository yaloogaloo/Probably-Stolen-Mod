[CmdletBinding()]
param(
    [string]$Card, [ValidateRange(0,7)][int]$Rank=5,
    [ValidateRange(0,3)][int]$Finish=0,
    [ValidateRange(-1,1)][float]$TiltX, [ValidateRange(-1,1)][float]$TiltY,
    [float]$Time=0,
    [ValidateRange(0,3)][int]$CrystalMode=0,
    [float]$CrystalStrength=1,
    [switch]$Baseline,
    [switch]$SilverTarget,
    [switch]$Motion,
    [ValidateRange(-1,10)][int]$DebugView=-1,
    [ValidateRange(64,8192)][int]$Width=768, [ValidateRange(64,8192)][int]$Height=864,
    [ValidateSet('Normal','Zoom','Detail')][string]$Size,
    [switch]$Sheet, [switch]$CompareFoil, [switch]$EnhOff,
    [string]$Candidate, [string]$Config, [string]$OutDir,
    [switch]$Suite, [switch]$Resident, [switch]$StopResident, [switch]$Open,
    [string]$Unity='D:\Unity\Hub\Editor\2021.3.45f2\Editor\Unity.exe',
    [ValidateRange(10,600)][int]$Timeout=150
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$project=Join-Path $root UnityFoilBuilder
$cache=Join-Path $project Library\FoilWorkbench
$logs=Join-Path $root logs\foil-workbench
$id=[guid]::NewGuid().ToString('N')
$job=Join-Path $cache $id
$log=Join-Path $logs "editor-$id.log"
$timer=[Diagnostics.Stopwatch]::StartNew()
function Resolve-FoilInput($path) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw "Missing input $path"}
    (Resolve-Path -LiteralPath $path).Path
}
try {
    foreach($d in $cache,$logs){[void][IO.Directory]::CreateDirectory($d)}
    if(!$Card){$Card=Join-Path $root Textures\cards\ygo_007.jpg}
    if(!$Config){$Config=Join-Path $root foil_tuning.json}
    if(!$OutDir){$OutDir=Join-Path $logs $id}
    $out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
    $action='render'
    if($Open){
        if($Resident -or $StopResident){throw '-Open cannot be combined with resident switches'}
        $action='open'
    }
    if($StopResident){$action='stop'}
    if($Size){
        if($PSBoundParameters.ContainsKey('Width') -or $PSBoundParameters.ContainsKey('Height')){
            throw 'Use either -Size or -Width/-Height'
        }
        switch($Size){
            Normal { $Width=140; $Height=202 }
            Zoom   { $Width=464; $Height=673 }
            Detail { $Width=928; $Height=1346 }
        }
    }
    if($Sheet){
        if(!$Size){throw 'Select -Size Normal, Zoom or Detail for -Sheet'}
        $Suite=$true
    }
    if($Open -and ($Sheet -or $CompareFoil)){throw 'Use -Sheet and -CompareFoil in screenshot mode'}
    if($Suite){
        if(!$PSBoundParameters.ContainsKey('TiltX')){$TiltX=.83}
        if(!$PSBoundParameters.ContainsKey('TiltY')){$TiltY=.81}
    }
    if($Candidate){$Candidate=Resolve-FoilInput $Candidate}
    $req=@{card=Resolve-FoilInput $Card; tuning=Resolve-FoilInput $Config; candidate=$Candidate
        width=$Width;height=$Height;rank=$Rank;finish=$Finish;x=$TiltX;y=$TiltY;view=$DebugView
        time=$Time;crystalMode=0;foilCandidate=(-not $Baseline);silverTarget=((-not $Baseline) -and ($Rank -eq 5) -and (-not $PSBoundParameters.ContainsKey('SilverTarget') -or $SilverTarget));timeDrive=$false
        crystalStrength=$CrystalStrength;crystalDensity=1;crystalSpectrum=1;crystalMetal=1;crystalParticle=1
        motion=[bool]$Motion
        output=$out;action=$action;suite=[bool]$Suite;cardOnly=[bool]$Size
        sheet=[bool]$Sheet;compareFoil=[bool]$CompareFoil
        enhOverride=[bool]$EnhOff;enhEnabled=(!$EnhOff)}
    $pidFile=Join-Path $cache editor.pid
    $editor=$null
    if(Test-Path -LiteralPath $pidFile){
        $editor=Get-Process -Id ([int][IO.File]::ReadAllText($pidFile)) -ErrorAction SilentlyContinue
        if($editor -and $editor.ProcessName -ne 'Unity'){$editor=$null}
        if(!$editor){[IO.File]::Delete($pidFile)}
    }
    $reuse=[bool]$editor
    if(!$reuse -and $StopResident){throw 'No resident editor'}
    [IO.File]::WriteAllText("$job.tmp",($req|ConvertTo-Json -Compress))
    if($reuse){
        [IO.File]::Move("$job.tmp","$job.queued")
    } else {
        $lock=Join-Path $project Temp\UnityLockfile
        if(Test-Path $lock){
            try { [IO.File]::Open($lock,'Open','Read','None').Dispose() }
            catch { throw 'Unity project locked. Wait for Editor import or leave Play Mode.' }
        }
        [IO.File]::Move("$job.tmp","$job.active")
        $argsList="-projectPath ""$project"" -logFile ""$log"" -force-d3d11 -executeMethod FoilWorkbench.Queue.Run -foilJob ""$job.active"" -batchmode"
        if($Resident){$argsList+=' -foilStay'}
        if($Open){
            $editor=Start-Process -FilePath $Unity -ArgumentList ($argsList.Replace(' -batchmode','')) -PassThru
        } else {
            $editor=Start-Process -FilePath $Unity -ArgumentList $argsList -PassThru -WindowStyle Hidden
        }
    }
    while(!(Test-Path -LiteralPath "$job.done")){
        if($editor.HasExited){throw "Unity exited $($editor.ExitCode). See $log"}
        if($timer.Elapsed.TotalSeconds -gt $Timeout){throw "Timed out waiting for editor $($editor.Id). Check Editor log and Play Mode."}
        Start-Sleep -Milliseconds 160
    }
    $r=[IO.File]::ReadAllText("$job.done")|ConvertFrom-Json
    if(($StopResident -and !$r.exitCode) -or (!$Open -and !$reuse -and (!$Resident -or $r.exitCode))){
        if(!$editor.WaitForExit(15000)){throw 'Editor exit pending'}
    }
    [ordered]@{exitCode=$r.exitCode;status=$r.status;error=$r.error;editor=$editor.Id;reused=$reuse
        seconds=[math]::Round($timer.Elapsed.TotalSeconds,2);gpu=$r.gpu;api=$r.api;shader=$r.shader
        rank=$r.rank;view=$r.view;card=$r.card;structure=$r.structure;sha256=$r.structureHash
        frames=$r.frames;sheet=$r.sheet;analysis=$r.analysis;directory=$out} | ConvertTo-Json -Depth 5 -Compress
    exit $r.exitCode
} catch {
    [ordered]@{exitCode=1;status='error';error=$_.Exception.Message;log=$log}|ConvertTo-Json -Compress
    exit 1
} finally {
    foreach($ext in 'done','tmp','queued'){[IO.File]::Delete("$job.$ext")}
    if($editor -and $editor.HasExited){[IO.File]::Delete("$job.active")}
}
