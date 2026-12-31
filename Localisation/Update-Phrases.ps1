<#
Collects every phrase that can be translated, and writes them to Localisation\Phrases.json, which translators start from.
Run it after changing text. It also says what each language in Assets\Languages is missing, and lists phrases that
differ only by case or punctuation, as those are better made the same.
#>
$ErrorActionPreference = 'Stop'
$app = Split-Path $PSScriptRoot -Parent
$repos = Split-Path $app -Parent
$mvvm = Join-Path $repos 'ODMVVM'
$journal = Join-Path $repos 'EliteJournalReader\EliteJournalReader'

# Enums shown by name. Any in the app with a [Description] are found without being listed.
$enums = 'StarType', 'PlanetClass', 'AtmosphereClass', 'PowerplayState', 'OrganicScanStage', 'OrganicScanState', 'Volcanism', 'TerraformState',
         'CrewStatus', 'StarLuminosity', 'Temperature', 'Pressure', 'Distance', 'CodexEntryHistory', 'LandingPadSize', 'Theme', 'NotificationTheme', 'BuildItemSorting', 'CarrierCommoditySorting'

$phrases = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
$problems = New-Object 'System.Collections.Generic.List[string]'

function Add-Phrase([string]$text, [string]$file) {
    # The app adds the spaces at the ends itself
    $text = $text.Trim()
    if ($text -cmatch '\p{L}' -and -not $phrases.ContainsKey($text)) { $phrases[$text] = $file }
}

# From an enum in .NET
foreach ($text in 'Ascending', 'Descending') { Add-Phrase $text 'ListSortDirection' }

function Get-Sources([string]$folder, [string]$filter) {
    Get-ChildItem $folder -Recurse -File -Filter $filter | Where-Object { $_.FullName -notmatch '\\(obj|bin|Localisation)\\' }
}

# Reads the string that starts at $script:at, and leaves $script:at after it. Values in it become numbers.
function Read-Literal([string]$code) {
    $isFormat = $code[$script:at] -eq '$'
    if ($isFormat) { $script:at++ }
    $script:at++
    $text = New-Object System.Text.StringBuilder
    $number = 0
    while ($code[$script:at] -ne '"') {
        $c = $code[$script:at]
        if ($c -eq '\') {
            $next = $code[$script:at + 1]
            $script:at += 2
            if ($next -ceq 'u') {
                [void]$text.Append([char][Convert]::ToInt32($code.Substring($script:at, 4), 16))
                $script:at += 4
            }
            else {
                [void]$text.Append($(switch -CaseSensitive ($next) { 'n' { "`n" } 'r' { "`r" } 't' { "`t" } default { $next } }))
            }
        }
        elseif ($isFormat -and $c -eq '{' -and $code[$script:at + 1] -ne '{') {
            $script:at++
            $start = -1
            $depth = 0
            while ($depth -gt 0 -or $code[$script:at] -ne '}') {
                $c = $code[$script:at]
                if ($c -eq '"' -or ($c -eq '$' -and $code[$script:at + 1] -eq '"')) { [void](Read-Literal $code); continue }
                if ('([{'.Contains($c)) { $depth++ }
                elseif (')]}'.Contains($c)) { $depth-- }
                elseif ($depth -eq 0 -and $start -lt 0 -and ($c -eq ':' -or $c -eq ',')) { $start = $script:at }
                $script:at++
            }
            $format = if ($start -ge 0) { $code.Substring($start, $script:at - $start) } else { '' }
            [void]$text.Append("{$number$format}")
            $number++
            $script:at++
        }
        elseif ($isFormat -and ($c -eq '{' -or $c -eq '}')) {
            [void]$text.Append("$c$c")
            $script:at += 2
        }
        else {
            [void]$text.Append($c)
            $script:at++
        }
    }
    $script:at++
    return $text.ToString()
}

$appCode = @(Get-Sources $app '*.cs')
$mvvmCode = @(Get-Sources $mvvm '*.cs')

foreach ($file in $appCode + $mvvmCode) {
    $code = [IO.File]::ReadAllText($file.FullName)
    foreach ($call in [regex]::Matches($code, '\b(?:Loc\.(?:Get|GetLive|Later|Format|Count)|ODTextExtension\.(?:Translate|Later|Format|Count))\(')) {
        $script:at = $call.Index + $call.Length
        $depth = 0
        $found = 0
        while ($depth -ge 0) {
            $c = $code[$script:at]
            if ($c -eq '"' -or ($c -eq '$' -and $code[$script:at + 1] -eq '"')) {
                $text = Read-Literal $code
                if ($depth -eq 0) { Add-Phrase $text $file.Name; $found++ }
                continue
            }
            if ($c -eq '(') { $depth++ } elseif ($c -eq ')') { $depth-- }
            elseif ($c -eq '+' -and $depth -eq 0 -and $found -gt 0) { $problems.Add("$($file.Name): joined with +: $text") }
            $script:at++
        }
    }

    if ($file.FullName.StartsWith($app)) {
        foreach ($enum in [regex]::Matches($code, '\benum (\w+)[^{]*\{([^}]*\[Description\([^}]*)\}')) { $enums += $enum.Groups[1].Value }
    }
}

foreach ($file in $appCode + $mvvmCode + @(Get-Sources $journal '*.cs')) {
    $code = [IO.File]::ReadAllText($file.FullName)
    foreach ($enum in [regex]::Matches($code, '\benum (\w+)[^{]*\{([^}]*)\}')) {
        if ($enums -cnotcontains $enum.Groups[1].Value) { continue }
        $body = [regex]::Replace($enum.Groups[2].Value, '//[^\n]*|/\*.*?\*/', '')
        foreach ($value in [regex]::Matches($body, '(?:\[Description\("([^"]*)"\)\]\s*)?(?:\[[^\]]*\]\s*)*\b([A-Za-z_]\w*)\s*(?:=[^,]*)?(?:,|$)')) {
            Add-Phrase $(if ($value.Groups[1].Success) { $value.Groups[1].Value } else { $value.Groups[2].Value }) $enum.Groups[1].Value
        }
    }
}

foreach ($file in @(Get-Sources $app '*.xaml') + @(Get-Sources $mvvm '*.xaml')) {
    $code = [IO.File]::ReadAllText($file.FullName)
    foreach ($text in [regex]::Matches($code, "\{(?:loc:(?:Text|Format)|\w+:ODText) (?:'((?:[^'\\]|\\.)*)'|([^'}]+))\}")) {
        $value = if ($text.Groups[1].Success) { $text.Groups[1].Value } else { $text.Groups[2].Value.Trim() }
        # XAML reads the entities first, then the escapes
        $value = [regex]::Replace([Net.WebUtility]::HtmlDecode($value), '\\(.)', '$1')
        if ($value.StartsWith('{}')) { $value = $value.Substring(2) }
        Add-Phrase $value $file.Name
    }
}

# Not .Keys, which gives the phrase "Keys" if there is one
$sorted = [string[]]$phrases.get_Keys()
[Array]::Sort($sorted, [StringComparer]::OrdinalIgnoreCase)

function ConvertTo-Quoted([string]$text) {
    '"' + $text.Replace('\', '\\').Replace('"', '\"').Replace("`n", '\n').Replace("`r", '\r').Replace("`t", '\t') + '"'
}

$lines = @($sorted | ForEach-Object { "    $(ConvertTo-Quoted $_): `"`"" })
$json = "{`n  `"code`": `"`",`n  `"name`": `"`",`n  `"author`": `"`",`n  `"texts`": {`n" + ($lines -join ",`n") + "`n  }`n}`n"
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'Phrases.json'), $json, (New-Object Text.UTF8Encoding $false))
"$($sorted.Count) phrases"

Add-Type -AssemblyName System.Web.Extensions
$reader = New-Object Web.Script.Serialization.JavaScriptSerializer
$reader.MaxJsonLength = [int]::MaxValue
foreach ($file in Get-ChildItem (Join-Path $app 'Assets\Languages') -Filter '*.json' -ErrorAction SilentlyContinue) {
    $texts = $reader.DeserializeObject([IO.File]::ReadAllText($file.FullName))['texts']
    $missing = @($sorted | Where-Object { -not $texts.ContainsKey($_) -or -not $texts[$_] })
    $unused = @($texts.get_Keys() | Where-Object { -not $phrases.ContainsKey($_) })
    "$($file.Name): $($missing.Count) missing, $($unused.Count) no longer used"
    $missing | Select-Object -First 20 | ForEach-Object { "  missing: $_" }
}

$sorted | Group-Object { ($_ -replace '[\s\p{P}]+', '').ToLowerInvariant() } | Where-Object { $_.Count -gt 1 } | ForEach-Object {
    'alike: ' + (($_.Group | ForEach-Object { "$(ConvertTo-Quoted $_) ($($phrases[$_]))" }) -join '  ')
}
$problems
