function Get-LowCoverageClasses {
    param(
        [Parameter(Mandatory)]
        [string]$ReportPath
    )

    $html = Get-Content -LiteralPath $ReportPath -Raw
    $coverageInfoMatch = [regex]::Match(
        $html,
        '<coverage-info>(?<content>.*?)</coverage-info>',
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase -bor [System.Text.RegularExpressions.RegexOptions]::Singleline
    )

    if (-not $coverageInfoMatch.Success) {
        throw "Could not find <coverage-info> in $ReportPath"
    }

    $classRowPattern = '<tr>\s*<td><a[^>]*>(?<name>.*?)</a></td>\s*<td[^>]*>(?<covered>\d+)</td>\s*<td[^>]*>(?<uncovered>\d+)</td>\s*<td[^>]*>\d+</td>\s*<td[^>]*>\d+</td>\s*<td[^>]*>(?<percentage>[\d.]+)%</td>'
    $classRows = [regex]::Matches(
        $coverageInfoMatch.Groups['content'].Value,
        $classRowPattern,
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase -bor [System.Text.RegularExpressions.RegexOptions]::Singleline
    )

    foreach ($row in $classRows) {
        $uncovered = [int]$row.Groups['uncovered'].Value
        $percentage = [double]$row.Groups['percentage'].Value

        if ($uncovered -ge 10 -and $percentage -lt 90) {
            [PSCustomObject]@{
                Name = [System.Net.WebUtility]::HtmlDecode($row.Groups['name'].Value)
                Uncovered = $uncovered
                Percentage = $percentage
            }
        }
    }
}

function Get-RiskHotspots {
    param(
        [Parameter(Mandatory)]
        [string]$ReportPath
    )

    $html = Get-Content -LiteralPath $ReportPath -Raw
    $riskHotspotsMatch = [regex]::Match(
        $html,
        '<risk-hotspots>(?<content>.*?)</risk-hotspots>',
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase -bor [System.Text.RegularExpressions.RegexOptions]::Singleline
    )

    if (-not $riskHotspotsMatch.Success) {
        throw "Could not find <risk-hotspots> in $ReportPath"
    }

    $rowPattern = '<tr>(?<row>.*?)</tr>'
    $rows = [regex]::Matches(
        $riskHotspotsMatch.Groups['content'].Value,
        $rowPattern,
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase -bor [System.Text.RegularExpressions.RegexOptions]::Singleline
    )

    foreach ($rowMatch in $rows) {
        $cells = [regex]::Matches(
            $rowMatch.Groups['row'].Value,
            '<td(?<attributes>[^>]*)>(?<value>.*?)</td>',
            [System.Text.RegularExpressions.RegexOptions]::IgnoreCase -bor [System.Text.RegularExpressions.RegexOptions]::Singleline
        )

        if ($cells.Count -eq 5) {
            $methodCell = $cells[2].Groups['value'].Value
            $titleMatch = [regex]::Match(
                $cells[2].Groups['attributes'].Value,
                'title="(?<title>[^"]*)"',
                [System.Text.RegularExpressions.RegexOptions]::IgnoreCase
            )

            $classHtml = $cells[1].Groups['value'].Value
            $methodHtml = if ($titleMatch.Success) { $titleMatch.Groups['title'].Value } else { $methodCell }

            [PSCustomObject]@{
                Assembly = [System.Net.WebUtility]::HtmlDecode(([regex]::Replace($cells[0].Groups['value'].Value, '<.*?>', '')).Trim())
                Class = [System.Net.WebUtility]::HtmlDecode(([regex]::Replace($classHtml, '<.*?>', '')).Trim())
                Method = [System.Net.WebUtility]::HtmlDecode(([regex]::Replace($methodHtml, '<.*?>', '')).Trim())
                CrapScore = [System.Net.WebUtility]::HtmlDecode(([regex]::Replace($cells[3].Groups['value'].Value, '<.*?>', '')).Trim())
                CyclomaticComplexity = [System.Net.WebUtility]::HtmlDecode(([regex]::Replace($cells[4].Groups['value'].Value, '<.*?>', '')).Trim())
            }
        }
    }
}

Export-ModuleMember -Function Get-LowCoverageClasses, Get-RiskHotspots
