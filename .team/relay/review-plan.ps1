# The subscription CLI is a one-shot, tool-free transport. Only use an
# advertised M4 provider. Neither the provider dump nor stderr is forwarded.
function Invoke-MCodeTransport($Runtime,[string[]]$Options,[string]$Text,[int]$WaitMs) {
    if ((Get-MCodeDigest $Runtime.Root) -cne $Runtime.Digest -or
        (Get-FileHash -LiteralPath $Runtime.Node).Hash -cne '9A4EB5F1C29C6A2E93852EAD46B999E284A6A5CA8BAB4D4E241D587D025A52DE') {
        Stop-ReviewCall 'version'
    }
    if ($Runtime.ConfigHash -and (Get-FileHash -LiteralPath $Runtime.ConfigPath).Hash -cne $Runtime.ConfigHash) { Stop-ReviewCall 'version' }
    $dir=[IO.Directory]::CreateTempSubdirectory('Miku-M4-')
    try {
        $start=[Diagnostics.ProcessStartInfo]::new($Runtime.Node)
        $start.UseShellExecute=$false
        $start.CreateNoWindow=$true
        $start.WorkingDirectory=$dir.FullName
        $start.Environment['MCODE_DISABLE_TELEMETRY']='1'
        $start.RedirectStandardOutput=$start.RedirectStandardError=$start.RedirectStandardInput=$true
        $start.StandardInputEncoding=$start.StandardOutputEncoding=$start.StandardErrorEncoding=[Text.UTF8Encoding]::new($false)
        $start.ArgumentList.Add($Runtime.Cli)
        foreach ($arg in $Options) { $start.ArgumentList.Add($arg) }
        $proc=[Diagnostics.Process]::Start($start)
        try {
            $out=$proc.StandardOutput.ReadToEndAsync()
            $err=$proc.StandardError.ReadToEndAsync()
            try {
                if (!$proc.StandardInput.WriteAsync($Text).Wait(10000)) { Stop-ReviewCall 'other' }
                $proc.StandardInput.Close()
            } catch {
                if ($proc.HasExited) {
                    $failure=Get-ReviewFailureCategory $err.Result
                    if (!$out.Result.Trim() -or $failure -in 'balance','credential','authorization') {
                        Stop-ReviewCall $failure (Get-ReviewWait $err.Result)
                    }
                }
                Stop-ReviewCall 'input'
            }
            if (!$proc.WaitForExit($WaitMs)) { Stop-ReviewCall 'network' }
            if ($proc.ExitCode) {
                $diagnostic=if ($err.Result.Trim()) { $err.Result } else { $out.Result }
                $reason=Get-ReviewFailureCategory $diagnostic
                if ($out.Result.Trim() -and $reason -in 'network','rate-limit','service') { Stop-ReviewCall 'ambiguous-output' }
                Stop-ReviewCall $reason (Get-ReviewWait $diagnostic)
            }
            if (!$out.Result.Trim()) { Stop-ReviewCall $(if ($err.Result) { Get-ReviewFailureCategory $err.Result } else { 'network' }) (Get-ReviewWait $err.Result) }
            $out.Result.Trim()
        } finally {
            if (!$proc.HasExited) { $proc.Kill($true); if (!$proc.WaitForExit(10000)) { throw 'M4 process cleanup failed' } }
            $proc.Dispose()
        }
    } finally {
        $dir.Refresh()
        if ($dir.LinkTarget -or $dir.GetFileSystemInfos().Count) { throw 'M4 unexpected temporary content' }
        $dir.Delete()
    }
}
function Get-M4Channel($Runtime,[bool]$Images,[bool]$Exhausted=$false) {
    $inventory=Invoke-ReviewRetry 'M4-inventory' (New-ReviewBudget 90000) {
        Invoke-MCodeTransport $Runtime @('provider','list','--json') '' ([int]$remainingMs)
    }
    try { $listing=$inventory|ConvertFrom-Json -ErrorAction Stop; $providers=$listing.providers } catch { Stop-ReviewCall 'protocol' }
    if (!$providers) { Stop-ReviewCall 'protocol' }
    $plan=@($providers|Where-Object { $_.active -and $_.kind -ceq 'minimax-oauth' -and
        ($_.models|Where-Object { $_.modelId -ceq 'MiniMax-M4' -and (!$Images -or ($_.attachment -is [bool] -and $_.attachment)) }) })
    # Verified 0.9.3 emits models:[] for OAuth. Its managed-login catalog
    # (chunk-B2ZZ3CSL.js) defines minimax/MiniMax-M4 with image attachments.
    $oauth=@($providers|Where-Object { $_.kind -ceq 'minimax-oauth' -and $_.active -is [bool] -and $_.active })
    if ($oauth.Count -gt 1) { Stop-ReviewCall 'authorization' }
    if ($oauth.Count -eq 1 -and $listing.minimaxModelSource -ceq 'token_plan' -and
        $oauth[0].providerId -ceq 'minimax_oauth' -and $oauth[0].enabled -is [bool] -and $oauth[0].enabled -and
        $oauth[0].models -is [array] -and $oauth[0].models.Count -eq 0) {
        if ($Runtime.Digest -cne '22B43DCD6B705A90A5A316BF50AA0CB924F93643FE773B1C3724198C9B70FD3F') {
            Stop-ReviewCall 'version'
        }
        $plan=@(@{providerId='minimax'})
    }
    if ($plan.Count -gt 1) { Stop-ReviewCall 'authorization' }
    if ($plan.Count -and $Exhausted) {
        [Console]::Error.WriteLine('[review] subscription quota exhausted (operator evidence required in PR); channel=official-api')
        return 'official-api'
    }
    if ($plan.Count) {
        if ($plan[0].providerId -cnotmatch '^[a-zA-Z0-9_-]+$') { Stop-ReviewCall 'protocol' }
        [Console]::Error.WriteLine('[review] channel=MPlan/GoPlan model=MiniMax-M4')
        return $plan[0].providerId+'/MiniMax-M4'
    }
    [Console]::Error.WriteLine('[review] MPlan/GoPlan unavailable: no active compatible OAuth M4; channel=official-api')
    'official-api'
}
function Invoke-M4Plan($Runtime,$Model,$Text,$Files,$Effort,$TimeoutSeconds,$Stats=(New-ReviewBudget (1000L*$TimeoutSeconds))) {
    if ($Model -cnotmatch '^[a-zA-Z0-9_-]+/MiniMax-M4$') { Stop-ReviewCall 'version' }
    # Official lightweight mode supplies no tool schemas; smart is the original CLI policy.
    $options=@('exec','--input','-','--model',$Model,'--effort',$Effort,'--advisor','off','--no-ptc','--mode','lightweight',
        '--permission','smart','--timeout',"$($TimeoutSeconds)s",'--max-steps','1','--output-format','text')
    foreach ($p in $Files.Keys) { $options+=@('--file',$p) }
    Invoke-ReviewRetry 'M4-plan' $Stats {
        foreach ($p in $Files.Keys) {
            if ((Get-FileHash -LiteralPath $p).Hash -cne $Files[$p]) { Stop-ReviewCall 'version' }
        }
        Invoke-MCodeTransport $Runtime $options $Text ([int]$remainingMs)
    }
}
function Invoke-M4Api($Uri,$Headers,[byte[]]$Payload,[int]$Seconds,$Stats=(New-ReviewBudget (1000L*$Seconds))) {
    Invoke-ReviewRetry 'M4-api' $Stats {
        try {
            $reply=Invoke-RestMethod -Method Post -Uri $Uri -Headers $Headers -Body $Payload -MaximumRedirection 0 -MaximumRetryCount 0 -TimeoutSec ([Math]::Max(1,[int][Math]::Floor($remainingMs/1000))) -ErrorAction Stop
        } catch {
            $errorRecord=$_
            $status=[int]$errorRecord.Exception.Response.StatusCode
            $reason=Get-ReviewFailureCategory "HTTP $status $($errorRecord.ErrorDetails.Message) $($errorRecord.Exception.Message)"
            if (!$status -and $reason -eq 'unknown') {
                for ($inner=$errorRecord.Exception;$inner;$inner=$inner.InnerException) {
                    if ($inner -is [TimeoutException] -or $inner -is [OperationCanceledException] -or
                        $inner -is [Net.Sockets.SocketException]) {
                        $reason='network';break
                    }
                }
            }
            $wait=0
            if ($status -eq 429 -and $errorRecord.Exception.Response.Headers.RetryAfter) {
                $wait=Get-ReviewWait "Retry-After: $($errorRecord.Exception.Response.Headers.RetryAfter)"
            }
            Stop-ReviewCall $reason $wait
        }
        if ($null -eq $reply -or ($reply -is [string] -and !$reply.Trim())) { Stop-ReviewCall 'network' }
        if ($reply.error) { Stop-ReviewCall (Get-ReviewFailureCategory "$($reply.error.type) $($reply.error.message)") }
        if ($reply.model -cne 'MiniMax-M4') { Stop-ReviewCall 'protocol' }
        if ($reply.stop_reason -eq 'max_tokens' -or
            !($reply.content|Where-Object { $_.type -eq 'text' -and $_.text.Trim() })) { Stop-ReviewCall 'empty-text' }
        $reply
    }
}
