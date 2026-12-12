# Core preview

The first preview covers only `AdamE.AppNav` for .NET 11. [The version file](../eng/preview-version) sets its NuGet version. Ordinary developer builds keep `0.0.0-local`.

## Check a candidate

Run the [contributor checks](../CONTRIBUTING.md#build-and-test) and `python3 eng/verify-preview.py` at the root of a Git checkout. Use Python 3.9 or later. The script uses only the standard library. It creates a fresh feed for each run and writes the verified package, symbols and SHA-256 checksums to `artifacts/preview/<version>/`.

A local pack includes working tree changes even when the repository metadata names `HEAD`. Only use artifacts from the release workflow, which checks for a clean checkout before packing.

The package check requires a net11.0 library, XML documentation, the repository README, an MIT license expression, matching Git revision and portable symbols. It rejects extra files and package dependencies. The [consumer](../eng/consumer/Program.cs) builds in a temporary directory with an empty NuGet cache and only the new local feed. It uses an exact package reference, navigates to an order by link, formats the typed route and checks that the presenter received the committed state. The script compares the DLL in the app output with the one in the package. The consumer opens the PDB from the symbols package against that DLL and checks for source documents. It also verifies that a truncated PDB and the consumer’s own PDB fail the same check.

CI runs [allocation tests](../tests/AdamE.AppNav.Tests/AllocationBudgetTests.cs) in Release on all three operating systems. The budgets cover synchronous work on the current thread with inputs prepared before measurement. Each test takes the lowest average of five rounds of 512 calls to limit interference from the runtime.

| Operation | Bytes per call on .NET 11.0.100 SDK, macOS ARM64 | Limit |
| --- | ---: | ---: |
| Match a typed order link | 528 | 640 |
| Format the typed route | 400 | 512 |
| Construct a canonical stack with an order under its parent | 1,800 | 2,176 |

When a budget fails, identify the extra allocations before considering a change to the limit. Include measurements and the reason in the pull request.

## Prepare a release

1. Review the public API, version file, packaged README and release notes. Merge the changes to `main` and wait for all four CI checks. Restrict creation, updates and deletion of release tags to the owner.
2. As owner, tag the reviewed commit with `v` followed by the version in the file, for example `v0.1.0-preview.1`. Creating the tag does not publish anything.
3. Dispatch [Prepare core preview](../.github/workflows/release.yml) on that tag with `gh workflow run release.yml --ref v0.1.0-preview.1`. The workflow checks the version and ancestry on `main`, then repeats CI at the tag. It has read-only access to the repository.
4. Wait for the **entire** run to succeed. Download the `packages` artifact from that run within seven days. In the extracted version directory run `shasum -a 256 -c SHA256SUMS`. Compare both hashes with the workflow log and the commit with the tag. Save the run URL, revision and hashes with the release record.

## Publish as owner

Only the owner publishes to NuGet.org. From the verified directory, supply the NuGet credential through the .NET 11 CLI's `NUGET_API_KEY` environment variable. Keep the matching symbols alongside the package. Run the following once, substituting the reviewed version if it changes.

```sh
dotnet nuget push AdamE.AppNav.0.1.0-preview.1.nupkg --source https://api.nuget.org/v3/index.json
```

Check package and symbol processing on NuGet.org. If either fails, check which upload succeeded before retrying. Never reuse a published version for changed bytes. Once the package is indexed, restore the exact preview from NuGet.org into a new consumer with an empty cache. Record the public link, move the released API entries into `PublicAPI.Shipped.txt` keeping the nullable header in both files, update the publication status in the documentation and contributing guide, and close milestone 12 in the roadmap.
