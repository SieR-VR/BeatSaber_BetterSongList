# Requires PowerShell 7 and a Release build. Scores and stars can change on reweight.
$ErrorActionPreference = "Stop"
$dll = [Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot/../bin/BetterSongList.dll").Path)
$type = $dll.GetType("BetterSongList.Util.ScoreSaberV3", $true)
$hash = "DC9F1A620DB484679EA7EB0004BFEAFD1C02E5FB"
$api = "https://scoresaber.com/api/v2"
function Get-Rating([int]$difficulty, $token = [Threading.CancellationToken]::None) {
    $type.GetMethod("Load").Invoke($null, @($hash, "Standard", $difficulty, $token)).GetAwaiter().GetResult()
}

$cancel = [Threading.CancellationTokenSource]::new()
$cancel.Cancel()
try {
    Get-Rating 9 $cancel.Token
    throw "Canceled lookup succeeded"
} catch [OperationCanceledException] {
    Write-Output "Cancellation OK"
} finally {
    $cancel.Dispose()
}

foreach ($difficulty in 9, 7) {
    $rating = Get-Rating $difficulty
    $board = Invoke-RestMethod "$api/leaderboards/hash/$hash/SoloStandard/${difficulty}?realmId=2"
    if ($rating.Stars -ne [float]$board.realm.stars -or $rating.Stars -le 0) { throw "Star mismatch" }
    if (![object]::ReferenceEquals($rating, (Get-Rating $difficulty))) { throw "Cache miss" }
    $scores = Invoke-RestMethod "$api/leaderboards/$($board.id)/scores?realmId=2&limit=10"
    $score = $scores.data | Where-Object { $_.modifiedScore -eq $_.unmodifiedScore -and $_.pp -gt 0 } | Select-Object -First 1
    if (!$score) { throw "No suitable score" }
    $estimate = $rating.Estimate($score.accuracy)
    if ($null -eq $estimate -or [Math]::Abs($score.pp - $estimate) -gt 0.001) { throw "PP mismatch: $estimate vs $($score.pp)" }
    Write-Output "$difficulty / $($rating.Stars) stars / $estimate PP"
}

$missing = Get-Rating 1
if ($missing.Stars -ne 0 -or $null -ne $missing.Estimate(.95)) { throw "Unknown difficulty returned a rating" }
Write-Output "Missing difficulty OK"
