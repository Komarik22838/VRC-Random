#requires -Version 7.0
# Run in a trusted working copy. Uses the local publisher key and GitHub CLI.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$repo='repos/Komarik22838/VRC-Random'
$gh=(Get-Command gh.exe -ErrorAction SilentlyContinue).Source
if(!$gh){$gh=Join-Path $env:ProgramFiles 'GitHub CLI\gh.exe'}
$files=@('App.cs','Translate.cs','Data.cs','Snapshot.cs','Update.cs','UpdateTests.cs','ProgramUpdate.cs','public.xml','publish.ps1','sync.ps1','Layout.xaml','build.ps1','README.txt','search.json','catalog.gz','links.gz')
function Invoke-RepoApi($path,$body=$null,$method='POST'){
 if($null -eq $body){$json=& $gh api "$repo/$path"}
 else{$json=$body | ConvertTo-Json -Compress -Depth 12 | & $gh api "$repo/$path" --method $method --input -}
 if($LASTEXITCODE){throw "GitHub API failed: $path"}
 $json | ConvertFrom-Json
}
function Get-GitHash([byte[]]$bytes){
 $prefix=[Text.Encoding]::ASCII.GetBytes("blob $($bytes.Length)"+[char]0)
 $sha=[Security.Cryptography.SHA1]::Create()
 try{[void]$sha.TransformBlock($prefix,0,$prefix.Length,$prefix,0)
 [void]$sha.TransformFinalBlock($bytes,0,$bytes.Length)
 [BitConverter]::ToString($sha.Hash).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
}
$head=Invoke-RepoApi 'commits/main'
$tree=Invoke-RepoApi "git/trees/$($head.commit.tree.sha)?recursive=1"
if($tree.truncated){throw 'Incomplete tree'}
$old=@{}
foreach($item in $tree.tree){$old[$item.path]=$item.sha}
$remote=Invoke-RepoApi "contents/latest.json?ref=$($head.sha)"
$prior=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($remote.content))|ConvertFrom-Json
$stage=Join-Path $PSScriptRoot 'feed'
$paths=[ordered]@{'README.md'=(Join-Path $root 'README.md');'VRC-Random.exe'=(Join-Path $stage 'VRC-Random.exe');'latest.json'=(Join-Path $stage 'latest.json')}
foreach($name in $files){$paths["src/$name"]=Join-Path $PSScriptRoot $name}
$unexpected=Get-ChildItem $PSScriptRoot -Filter '*.cs' | Where-Object Name -NotIn $files
if($unexpected){throw 'Review new source files and add them to the publication list.'}
Push-Location $PSScriptRoot
try{
 & ./build.ps1 -Checks
 $test=Start-Process './VRC Random.exe' -WorkingDirectory $PSScriptRoot -ArgumentList '--test' -WindowStyle Hidden -Wait -PassThru
 if($test.ExitCode){throw 'UI tests failed'}
 & ./build.ps1
 $v=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $PSScriptRoot 'VRC Random.exe')).Version
 if($v -le [version]$prior.version){throw 'Increase the assembly version before publishing.'}
 & ./publish.ps1 -Target $stage
}finally{Pop-Location}
$m=Get-Content $paths['latest.json'] -Raw|ConvertFrom-Json
if($m.version -ne $v.ToString() -or (Get-FileHash $paths['VRC-Random.exe']).Hash -ne $m.sha256){throw 'Manifest mismatch'}
$changes=@()
foreach($path in $paths.Keys){
 $bytes=[IO.File]::ReadAllBytes($paths[$path])
 $hash=Get-GitHash $bytes
 if($old[$path] -eq $hash){continue}
 $blob=Invoke-RepoApi 'git/blobs' @{encoding='base64';content=[Convert]::ToBase64String($bytes)}
 if($blob.sha -ne $hash){throw "Blob mismatch: $path"}
 $changes+=@{path=$path;mode='100644';type='blob';sha=$hash}
 Write-Host "Prepared $path"
}
foreach($path in $old.Keys){
 if($path -match '^VRC-Random-\d+\.\d+\.\d+\.\d+\.exe$'){
  $changes+=@{path=$path;mode='100644';type='blob';sha=$null}
 }
}
$new=Invoke-RepoApi 'git/trees' @{base_tree=$head.commit.tree.sha;tree=$changes}
$actor=@{name='Komarik22838';email='184432770+Komarik22838@users.noreply.github.com'}
$commit=Invoke-RepoApi 'git/commits' @{message="VRC Random $($v.ToString(3))";tree=$new.sha;parents=@($head.sha);author=$actor;committer=$actor}
$ref=Invoke-RepoApi 'git/refs/heads/main' @{sha=$commit.sha;force=$false} 'PATCH'
if($ref.object.sha -ne $commit.sha){throw 'Branch verification failed'}
Write-Host "Published $($commit.html_url)"

