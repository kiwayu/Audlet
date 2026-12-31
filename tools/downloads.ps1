# Prints the download count of each installer on GitHub, per release and in total.
# A count is a download, not a person: in-app updates, repeat downloads and bots all add to it.
$releases = Invoke-RestMethod 'https://api.github.com/repos/kiwayu/Audlet/releases?per_page=100' -Headers @{ 'User-Agent' = 'Audlet-downloads' }
$rows = foreach ($r in $releases) {
  $setup = $r.assets | Where-Object { $_.name -like 'Audlet-Setup-*.exe' }
  [pscustomobject]@{ Release = $r.tag_name; Published = ([datetime]$r.published_at).ToString('yyyy-MM-dd'); Installer = [int]($setup | Measure-Object download_count -Sum).Sum }
}
$rows | Format-Table -AutoSize
"Total installer downloads: $(($rows | Measure-Object Installer -Sum).Sum)"
