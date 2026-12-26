# Tests a finished download the way someone uses it: unzip it, start it, open the page, run a solution, stop it.
# release.yml runs this on each system before the zip can be published. On your computer, with any zip:
#   pwsh .github/test-download.ps1 -Zip dist/InterviewPractice-win-x64.zip
# It uses its own port and an empty work folder, so a running InterviewPractice and your work aren't touched.
param(
    [Parameter(Mandatory)] [string] $Zip,
    [string] $Version = '1.0.0',  # what the program should say it is; builds that aren't releases say 1.0.0
    [int] $Port = 5391,
    [int] $StartSeconds = 120     # the first start can be slow while a virus scanner reads the new files
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$url = "http://127.0.0.1:$Port"
$solution = Join-Path $PSScriptRoot '../verify/1.reference.passed.cs'
$temp = Join-Path ([IO.Path]::GetTempPath()) "download-test-$([Guid]::NewGuid().ToString('N'))"
$work = Join-Path $temp 'work'
$output = Join-Path $temp 'output.txt'
$errors = Join-Path $temp 'errors.txt'
$process = $null
$savedWorkDir = $env:WORK_DIR

function Assert-That([bool] $ok, [string] $what) {
    if (-not $ok) { throw "Not OK: $what" }
    Write-Host "OK   $what"
}

try {
    New-Item -ItemType Directory -Path $work | Out-Null
    # unzip keeps the file permissions, so a program that lost its right to run is caught here too.
    if ($IsWindows) { Expand-Archive $Zip $temp } else { unzip -q $Zip -d $temp; if ($LASTEXITCODE) { throw "unzip failed: $LASTEXITCODE" } }
    $folder = Join-Path $temp 'InterviewPractice'
    $program = Join-Path $folder ($IsWindows ? 'InterviewPractice.exe' : 'InterviewPractice')
    Assert-That (Test-Path $program) 'the zip has the program in an InterviewPractice folder'

    # Something else answering on the port would make the checks below test the wrong program.
    $inUse = $false
    try { [Net.Sockets.TcpClient]::new('127.0.0.1', $Port).Dispose(); $inUse = $true } catch { }
    Assert-That (-not $inUse) "port $Port is free"

    $env:WORK_DIR = $work
    $start = @{ FilePath = $program; ArgumentList = '--no-browser', '--urls', $url; WorkingDirectory = $folder; PassThru = $true
        RedirectStandardOutput = $output; RedirectStandardError = $errors }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process @start
    $null = $process.Handle # keeps the exit code readable after it ends

    $app = $null
    while (-not $app) {
        if ($process.HasExited) { throw "Not OK: the program ended while starting, with exit code $($process.ExitCode)" }
        if ($timer.Elapsed.TotalSeconds -gt $StartSeconds) { throw "Not OK: the program didn't answer within $StartSeconds seconds" }
        try { $app = Invoke-RestMethod "$url/api/app" -TimeoutSec 5 } catch { Start-Sleep -Milliseconds 500 }
    }
    Assert-That ($app.name -eq 'InterviewPractice' -and $app.pid -eq $process.Id) "it starts ($([Math]::Round($timer.Elapsed.TotalSeconds, 1)) s)"
    Assert-That ($app.version -eq $Version) "it says it's version $Version (it says $($app.version))"

    Assert-That ((Invoke-WebRequest "$url/" -TimeoutSec 30).Content.Contains('chatPanel')) 'the page loads'
    foreach ($file in 'app.js', 'app.css', 'vs/loader.js', 'vs/editor/editor.main.js') {
        $response = Invoke-WebRequest "$url/$file" -TimeoutSec 30 -SkipHttpErrorCheck
        Assert-That ($response.StatusCode -eq 200 -and $response.RawContentLength -gt 0) "the page's $file is there"
    }
    $today = Get-Date -Format 'yyyy-MM-dd'
    $problems = Invoke-RestMethod "$url/api/problems?today=$today" -TimeoutSec 30
    $shipped = (Get-ChildItem (Join-Path $PSScriptRoot '../problems') -Filter *.json).Count + (Get-ChildItem (Join-Path $PSScriptRoot "../problems/projects") -Directory).Count
    Assert-That ($problems.Count -eq $shipped) "it has all $shipped problems (it has $($problems.Count))"
    Assert-That ((Invoke-RestMethod "$url/api/written/ai" -TimeoutSec 30).items.Count -gt 0) 'it has the written questions'

    # Compiling and the separate process that runs the code differ most between systems.
    $saved = (Invoke-RestMethod "$url/api/problems/1" -TimeoutSec 30).work
    $saved.code = [IO.File]::ReadAllText($solution)
    $body = @{ work = $saved; submit = $false; today = $today } | ConvertTo-Json -Depth 20
    $run = Invoke-RestMethod "$url/api/problems/1/run" -Method Post -ContentType 'application/json' -Body $body -TimeoutSec 60
    Assert-That ($run.result.status -eq 'passed') "it compiles and runs a solution ($($run.result.status), $($run.result.passed)/$($run.result.total) tests)"
    Assert-That (Test-Path (Join-Path $work '1-two-sum/Solution.cs')) 'it saves the work in the work folder'
    # JavaScript: a solution, and endless recursion, which needs the big stack its thread asks for on each system.
    foreach ($case in @('1.reference.passed.js', 'passed'), @('1.stack-overflow.runtime-error.js', 'runtime-error')) {
        $saved = (Invoke-RestMethod "$url/api/problems/1" -TimeoutSec 30).work
        $saved.lang = 'javascript'
        $saved.code = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "../verify/$($case[0])"))
        $body = @{ work = $saved; submit = $false; today = $today } | ConvertTo-Json -Depth 20
        $run = Invoke-RestMethod "$url/api/problems/1/run" -Method Post -ContentType 'application/json' -Body $body -TimeoutSec 60
        Assert-That ($run.result.status -eq $case[1] -and $run.result.tests[0].error -notlike '*crashed*') "it runs $($case[0]) ($($run.result.status))"
    }
    $sim = Invoke-RestMethod "$url/api/problems/1/simulate" -Method Post -ContentType 'application/json' -Body '{"test":"example-0"}' -TimeoutSec 60
    Assert-That ($sim.result.tests[0].steps.Count -gt 0) 'it simulates the reference solution'

    Invoke-RestMethod "$url/api/app/stop" -Method Post -TimeoutSec 30 | Out-Null
    Assert-That ($process.WaitForExit(20000)) 'it stops when asked'
    Assert-That ($process.ExitCode -eq 0) "it ends without an error (exit code $($process.ExitCode))"
    Write-Host 'The download works.'
}
catch {
    Write-Host "$_"
    # Why: what it wrote while starting, and its log.
    foreach ($file in @($output, $errors) + @(Get-ChildItem (Join-Path $work 'logs') -File -ErrorAction SilentlyContinue | ForEach-Object FullName)) {
        if (Test-Path $file) { Write-Host "--- $(Split-Path $file -Leaf)"; Get-Content $file -Tail 100 | Write-Host }
    }
    Write-Host 'The download does NOT work.'
    exit 1
}
finally {
    if ($process -and -not $process.HasExited) { $process.Kill($true); $null = $process.WaitForExit(10000) }
    $env:WORK_DIR = $savedWorkDir
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}
