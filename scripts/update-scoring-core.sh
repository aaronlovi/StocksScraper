#!/usr/bin/env bash
# Moves EDGAR to a released version of the shared scoring core (stocks-scoring-core; Shared Scoring LLD 12, task E1).
#   scripts/update-scoring-core.sh vX.Y.Z
# Downloads the three InnoAndLogic.Scoring.* packages from the GitHub release into dotnet/packages/ (only the .nupkg
# files are committed; symbols stay on the release), removes the older ones, sets the versions in
# Stocks.DataModels.csproj (.Rules), Stocks.Persistence.csproj (.Data) and the test project (.TestCases) and restores.
# Nothing is changed unless all three references exist and every package downloads.
set -euo pipefail

if [ "$#" -ne 1 ]; then
    echo "usage: $0 vX.Y.Z" >&2
    exit 2
fi
tag="$1"
if ! [[ "$tag" =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "the version must look like v1.2.3, not '$tag'" >&2
    exit 2
fi
version="${tag#v}"

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
dotnet_dir="$repo_root/dotnet"
packages="$dotnet_dir/packages"
datamodels_csproj="$dotnet_dir/Stocks.DataModels/Stocks.DataModels.csproj"
persistence_csproj="$dotnet_dir/Stocks.Persistence/Stocks.Persistence.csproj"
tests_csproj="$dotnet_dir/Stocks.EDGARScraper.Tests/Stocks.EDGARScraper.Tests.csproj"
ids=(InnoAndLogic.Scoring.Rules InnoAndLogic.Scoring.Data InnoAndLogic.Scoring.TestCases)
base_url="https://github.com/aaronlovi/stocks-scoring-core/releases/download/$tag"

# The project file that references each package.
csproj_for() {
    case "$1" in
        InnoAndLogic.Scoring.Rules) echo "$datamodels_csproj" ;;
        InnoAndLogic.Scoring.Data) echo "$persistence_csproj" ;;
        InnoAndLogic.Scoring.TestCases) echo "$tests_csproj" ;;
    esac
}

reference_pattern() { echo "<PackageReference Include=\"$1\" Version=\"[^\"]*\" />"; }

# Checked first, so a missing reference changes nothing.
for id in "${ids[@]}"; do
    csproj="$(csproj_for "$id")"
    if ! grep -q "$(reference_pattern "$id")" "$csproj"; then
        echo "no PackageReference for $id in $csproj" >&2
        exit 1
    fi
done

download=$(mktemp -d)
trap 'rm -rf "$download"' EXIT
for id in "${ids[@]}"; do
    file="$id.$version.nupkg"
    echo "Downloading $file"
    curl -fsSL -o "$download/$file" "$base_url/$file"
done

mkdir -p "$packages"
for id in "${ids[@]}"; do
    rm -f "$packages/$id".*.nupkg "$packages/$id".*.snupkg
    mv "$download/$id.$version.nupkg" "$packages/"
done

for id in "${ids[@]}"; do
    sed -i "s|$(reference_pattern "$id")|<PackageReference Include=\"$id\" Version=\"$version\" />|" "$(csproj_for "$id")"
done

dotnet restore "$dotnet_dir/EDGARScraper.sln"

echo
echo "EDGAR now uses stocks-scoring-core $version:"
ls -1 "$packages"
echo "Next: dotnet build and dotnet test on dotnet/EDGARScraper.sln, the footprint check if the rules changed"
echo "(LLD 11.4), then commit dotnet/packages/, the three csproj files and any code changes together."
