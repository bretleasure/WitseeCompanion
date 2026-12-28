# Contributing to Witsee Companion

Bug reports, feature ideas, documentation fixes and code contributions are welcome. Please open an issue before starting a substantial change so we can agree on the scope and discuss any licensing questions.

## Reporting a problem

Include your Companion version, installation method, steps to reproduce, what you expected and what happened. Use synthetic data when sharing examples. Remove API tokens, account details, personal notes and other private information from logs and screenshots. Never upload an archive database or a key ring.

## Sending a pull request

1. Start from `main` and keep the change focused. Explain the problem and how the change affects users.
2. Follow the [development instructions](README.md#development) and run the offline tests. Add a regression test when it protects against a specific failure. For interface changes, include a screenshot with synthetic data when useful.
3. If you add or update a dependency, review its license and any bundled notices. Check the published application's `WitseeCompanion.Web.deps.json` against [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Update the package versions, copyright notices and license texts as needed, including those for native libraries.

To run the same notice check as CI, use Node.js and the .NET SDK from the repository root.

```sh
dotnet publish WitseeCompanion.Web -c Release -p:UseAppHost=false -o bin/notice-check
node deploy/verify-notices.mjs bin/notice-check
```

## Contribution terms

You retain copyright in your original work. By submitting a contribution for inclusion in Witsee Companion, you agree to license it under the [PolyForm Noncommercial License 1.0.0](LICENSE) and confirm that you have the right to do so.

Identify any third-party material in your pull request and include its source, license and required notices. Please discuss material with different terms before submitting it.
