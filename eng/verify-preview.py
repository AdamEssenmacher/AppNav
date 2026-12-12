"""Pack and exercise the core preview. Requires only Python 3, Git and the repository SDK."""

import hashlib
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from xml.etree import ElementTree
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
ID = "AdamE.AppNav"
LIB = f"lib/net11.0/{ID}"
REPOSITORY = "https://github.com/AdamEssenmacher/AppNav"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def inspect_package(path, version, commit):
    symbols = path.suffix == ".snupkg"
    expected = [
        "_rels/.rels", "[Content_Types].xml", f"{ID}.nuspec",
        "package/services/metadata/core-properties/nuget.psmdcp",
    ]
    expected += [LIB + ".pdb"] if symbols else ["README.md", LIB + ".dll", LIB + ".xml"]
    with ZipFile(path) as archive:
        require(sorted(archive.namelist()) == sorted(expected), f"Unexpected contents: {archive.namelist()}")
        require(archive.testzip() is None, f"Corrupt package: {path}")
        root = ElementTree.fromstring(archive.read(f"{ID}.nuspec"))
        metadata = root.find("{*}metadata")
        require(metadata.findtext("{*}id") == ID, "Wrong package ID")
        require(metadata.findtext("{*}version") == version, "Wrong package version")
        repo = metadata.find("{*}repository")
        require(repo.get("url") == REPOSITORY and repo.get("commit") == commit, "Wrong source revision")
        groups = metadata.findall("{*}dependencies/{*}group")
        require(len(groups) == 1 and groups[0].get("targetFramework") == "net11.0" and
                not metadata.findall(".//{*}dependency"), "Expected only net11.0 without dependencies")
        if symbols:
            require(metadata.find("{*}packageTypes/{*}packageType").get("name") == "SymbolsPackage",
                    "Expected a symbols package")
        else:
            license_element = metadata.find("{*}license")
            require(license_element.get("type") == "expression" and license_element.text == "MIT", "Wrong license")
            require(metadata.findtext("{*}readme") == "README.md" and
                    archive.read("README.md") == (ROOT / "README.md").read_bytes(), "Wrong README")
            docs = ElementTree.fromstring(archive.read(LIB + ".xml"))
            require(docs.findtext("assembly/name") == ID and docs.find("members/member") is not None,
                    "Missing public XML documentation")


def run_consumer(work, feed, version):
    # Only the two consumer files and SDK selection cross the checkout boundary.
    for name in ("Program.cs", "Consumer.csproj"):
        shutil.copy(ROOT / "eng/consumer" / name, work)
    shutil.copy(ROOT / "global.json", work)
    (work / "NuGet.config").write_text(
        '<configuration><packageSources><clear/><add key="preview" value="feed"/></packageSources></configuration>'
    )
    prop = f"-p:PreviewVersion={version}"
    subprocess.run(["dotnet", "restore", prop, "--configfile", "NuGet.config",
                    "--packages", str(work / "cache")], cwd=work, check=True)
    pdb = work / f"{ID}.pdb"
    with ZipFile(feed / f"{ID}.{version}.snupkg") as symbols:
        pdb.write_bytes(symbols.read(LIB + ".pdb"))
    subprocess.run(["dotnet", "run", "-c", "Release", "--no-restore", prop, "--", str(pdb)],
                   cwd=work, check=True)
    with ZipFile(feed / f"{ID}.{version}.nupkg") as package:
        require((work / f"bin/Release/net11.0/{ID}.dll").read_bytes() == package.read(LIB + ".dll"),
                "Consumer did not use the packed assembly")


def main():
    version = (ROOT / "eng/preview-version").read_text().strip()
    require(re.fullmatch(r"0\.[1-9][0-9]*\.0-preview\.[1-9][0-9]*", version), "Expected a preview version")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT):
        print("Local changes detected. The package records HEAD but may contain uncommitted changes.", flush=True)
    with tempfile.TemporaryDirectory() as directory:
        work = Path(directory)
        feed = work / "feed"
        subprocess.run(["dotnet", "pack", f"src/{ID}", "-c", "Release", f"-p:Version={version}",
                        "-o", str(feed)], cwd=ROOT, check=True)
        files = [feed / f"{ID}.{version}.{suffix}" for suffix in ("nupkg", "snupkg")]
        for path in files:
            inspect_package(path, version, commit)
        run_consumer(work, feed, version)

        output = ROOT / "artifacts/preview" / version
        output.mkdir(parents=True, exist_ok=True)
        with (output / "SHA256SUMS").open("w", newline="\n") as manifest:
            for path in files:
                shutil.copy(path, output)
                line = f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.name}"
                print(line)
                print(line, file=manifest)
        print(f"Verified {ID} {version} in {output} (repository metadata: {commit})")


if __name__ == "__main__":
    main()
