Simply rebuilt with nuget, all changes in FishEggUtility.cs

$env:NUGET_PACKAGES = "$HOME\.nuget\packages"
& "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\msbuild.exe" Project.csproj -t:Restore -p:RestorePackagesPath="$env:NUGET_PACKAGES" -p:RestoreFallbackFolders=
