# Only fixed classifications and public package metadata go to diagnostics.
function Get-ReviewFailureCategory([string]$Diagnostic) {
    $pattern = '(?i)\b(?:HTTP(?:/\d+(?:\.\d+)?)?|status(?:[ _-]?code)?)\b["'']?[\t ]*[:=]?[\t ]*["'']?([45][0-9]{2})\b'
    $codes = @([regex]::Matches($Diagnostic,$pattern) | ForEach-Object { $_.Groups[1].Value })
    if ($Diagnostic -match '(?m)^\s*([45]\d\d)\b') { $codes+=$Matches[1] }
    if ($Diagnostic -match 'MISSING[ _-]CREDENTIAL|missing api key|not logged in|未登录|缺少凭据') { return 'credential' }
    if ($codes -contains '402' -or $Diagnostic -match 'INSUFFICIENT[ _-](BALANCE|CREDIT|FUNDS)|余额不足|balance insufficient|\bbalance\b(?!\s*[:=]\s*\d)') { return 'balance' }
    if ($codes -match '^40[13]$' -or $Diagnostic -match 'UNAUTHORIZED|FORBIDDEN|\bauthorization\b|INVALID[ _-]API[ _-]KEY|authentication_error|permission_error') { return 'authorization' }
    if ($Diagnostic -match 'ptcRuntime|startup failed|required plugin') { return 'startup' }
    if ($codes.Count) {
        if ($codes -notmatch '^(408|429|500|502|503|504)$') { return 'unknown' }
        if ($codes -contains '429') { return 'rate-limit' }
        if ($codes -contains '408') { return 'network' }
        return 'service'
    }
    if ($Diagnostic -match 'rate[ _-]limit|too many requests') { return 'rate-limit' }
    if ($Diagnostic -match 'ECONN(RESET|REFUSED|ABORTED)|ETIMEDOUT|ENOTFOUND|EAI_AGAIN|connection reset|name resolution|DNS lookup|DNS failure|TLS handshake|TLS error|timed? ?out|no response|网络超时|连接重置') { return 'network' }
    'unknown'
}
function Stop-ReviewCall([string]$Class) {
    $ex = [InvalidOperationException]::new("Review stopped ($Class)")
    $ex.Data['ReviewFailure']=$Class
    throw $ex
}
function Invoke-ReviewRetry([string]$Channel,[hashtable]$Budget,[scriptblock]$Operation) {
    while ($true) {
        $Budget.Attempt++
        $attempt=$Budget.Attempt
        $remainingMs=$Budget.Limit-$Budget.Clock.ElapsedMilliseconds
        if ($remainingMs -le 0) { throw 'Review deadline reached' }
        $tag="[review] $Channel attempt=$attempt"
        try {
            $value=& $Operation
            [Console]::Error.WriteLine("$tag result=success elapsedMs=$($Budget.Clock.ElapsedMilliseconds)")
            return $value
        } catch {
            $class=$_.Exception.Data['ReviewFailure']
            if (!$class) {
                $class=if ($_.Exception -is [FormatException]) {'format'} elseif ($_.Exception -is [TimeoutException]) {'timeout'} else {'other'}
            }
            [Console]::Error.WriteLine("$tag result=$class elapsedMs=$($Budget.Clock.ElapsedMilliseconds)")
            if ($class -notin 'network','rate-limit','service' -or $Budget.Retries -ge 3) { throw }
            $delay=@(2000,5000,10000)[$Budget.Retries]+(Get-Random -Minimum 0 -Maximum 501)
            if ($Budget.Clock.ElapsedMilliseconds+$delay+1000 -ge $Budget.Limit) { throw }
            $Budget.Retries++
            [Console]::Error.WriteLine("$tag retry=$($Budget.Retries)/3 delayMs=$delay")
            Start-Sleep -Milliseconds $delay
        }
    }
}
function New-ReviewBudget([long]$Limit) {
    @{Clock=[Diagnostics.Stopwatch]::StartNew();Limit=$Limit;Attempt=0;Retries=0}
}
