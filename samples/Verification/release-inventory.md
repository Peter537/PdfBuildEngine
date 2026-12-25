# PdfBuildEngine 0.1.0 distribution contents

The source repository includes the library, documentation, samples, tests and verification tools. The package check allows only the documented entries and compares the guides and API fixture with the checkout.

| Paths | Purpose, references and provenance | Release disposition |
| --- | --- | --- |
| `.gitignore`, `Directory.Build.props`, `PdfBuildEngine.slnx`, `LICENSE`, `README.md` | Git exclusions, shared compiler settings, build entry point, MIT terms and project introduction. The project includes `LICENSE` and `README.md` through explicit pack entries. | Public source. The notice and README also ship in the package. |
| `.github/workflows/release-nuget.yml` | Manual candidate dry run and artifact-only Trusted Publishing from `main`. The workflow pins its actions and dry-run SDK, and uses the release validator in `samples/Verification`. | Source only. The workflow uploads the package and release receipt. |
| `src/PdfBuildEngine/**` | MIT-licensed library source and project. The solution builds a `net10.0` assembly with XML comments and zero runtime package dependencies. | Public source. Only `lib/net10.0/PdfBuildEngine.dll` and `lib/net10.0/PdfBuildEngine.xml` ship from this group in the package. |
| `docs/getting-started.md`, `docs/usage.md`, `docs/persistence.md`, `docs/record-and-replay.md`, `docs/verification.md`, `docs/reference/{README,composition,persistence,rendering}.md` | MIT-licensed guides linked from the README and one another. The member reference is generated from assembly XML and the API fixture. The runner compiles the tutorial and recipe from their Markdown. | Public source and exact-byte package copies. |
| `docs/api-0.1.0.txt` | MIT-licensed signature fixture used by the package consumer and the reference generator. The packaged copy lets consumers inspect the baseline associated with the shipped assembly. | Public source and exact-byte package copy. |
| `docs/architecture.md` | MIT-licensed contributor walkthrough of implementation and ownership. | Public source. |
| `tests/PdfBuildEngine.Tests/**`, `benchmarks/PdfBuildEngine.Benchmarks/**` | MIT-licensed xUnit tests, inspectors, fixtures and optional benchmark. The solution and verification guide reference these projects. The test lock identifies its external development packages. | Public source. Resolved dependencies, build binaries and test results are local. |
| `samples/PdfBuildEngine.GettingStarted/{PdfBuildEngine.GettingStarted.csproj,Program.cs,PublishPdf.cs}` | MIT-licensed introductory CLI and caller-owned staging example. Referenced by the README, tutorial, gallery and corpus runner. | Public source. |
| `samples/PdfBuildEngine.Samples/**` apart from the generated outputs and asset exceptions below | MIT-licensed CLI, synthetic document recipes, project, gallery README and maintained preview sources. The solution and runner exercise the fixed, flow, media and gallery paths. | Public source. |
| `samples/PdfBuildEngine.Samples/Assets/**` | [Asset inventory](../PdfBuildEngine.Samples/Assets/README.md) records synthetic MIT artwork and the Liberation Sans font and accompanying SIL Open Font License. These inputs produce both gallery editions. | Public source. |
| `samples/PdfBuildEngine.Samples/Previews/{intro-letter,invoice,receipt,shipping-label,annual-report,field-manual,photo-inspection,catalogue,event-programme,landscape-schedule}-pdf17.pdf` | Exactly the ten linked [gallery previews](../PdfBuildEngine.Samples/README.md). Generated from the documented recipes and assets. `verify_gallery.py` independently checks both editions and compares the PDF 1.7 bytes with these previews. | Public source. |
| `samples/PdfBuildEngine.StressSamples/**` | MIT-licensed corpus generator and synthetic fixtures, including intentional negative controls. Used by the solution and the managed runner. | Public source. |
| `samples/Verification/**` outside build output | MIT-licensed orchestration scripts, Browser checker, package consumer, readback tools and authored roster. The [runner guide](README.md) identifies normal entry points. | Public source. Installed reader, system fonts and external tool binaries stay local. |
| `PdfBuildEngine.nuspec`, `[Content_Types].xml`, `_rels/.rels`, `package/services/metadata/core-properties/*.psmdcp` | NuGet SDK output describes the package, its license, target, relationships and container metadata. The pack check requires one core-properties entry. | Generated package entries. |
| Portable PDB, symbol package | The package check inspects the local Release PDB for its source path mapping. Owner approval and a final audit are required before shipping symbols. | Local evidence by default. |
| `bin/`, `obj/`, `TestResults/`, Python caches and user-specific IDE files | Local builds, test results and temporary files. | Excluded from the source distribution. |

The root `README.md` is also the NuGet readme. It uses canonical HTTPS links because the NuGet Gallery renderer requires absolute URLs for links to other documents. The link check resolves those destinations and anchors against the matching published-source paths and packaged copies. Other packaged guides use relative links within the package and canonical repository links for source-only files. Local packages omit commit metadata. A committed candidate carries the verified repository URL and source SHA in its nuspec. The workflow artifact contains the exact candidate and its release receipt.

## Generated sample PDFs

The four example outputs below can be regenerated locally. The repository excludes these exact paths and includes the ten linked gallery previews.

| Local file | Regeneration path |
| --- | --- |
| `samples/PdfBuildEngine.Samples/FixedDocument.pdf` | Samples CLI with `<new-file.pdf> --demo-font`. The corpus emits `public/fixed-pdf17.pdf` and its PDF 2.0 counterpart. |
| `samples/PdfBuildEngine.Samples/FlowDocument.pdf` | Samples CLI with `<new-file.pdf> --demo-font --flow`. The corpus emits `public/flow-pdf17.pdf` and its PDF 2.0 counterpart. |
| `samples/PdfBuildEngine.Samples/MediaDocument.pdf` | Samples CLI with `<new-file.pdf> --demo-font --media`. The corpus emits `public/media-pdf17.pdf` and its PDF 2.0 counterpart. |
| `samples/PdfBuildEngine.GettingStarted/GettingStarted.pdf` | Historical stock-summary output. The corpus regenerates this specimen through the Getting Started CLI with `--legacy-fixture --evidence` in the public and standalone pairs. The regular `<font.ttf> <new-file.pdf>` command writes the gallery letter. |
