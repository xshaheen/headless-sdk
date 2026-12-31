# CI and releases

How the workflows decide what to run, and how a version reaches each feed. Read it before you change a workflow, add a test class to a shard, or publish. [CONTRIBUTING.md](../../CONTRIBUTING.md#publish) lists the publishing steps.

## CI

- `main` requires the `final-status` job in `ci.yml`, so CI runs on every pull request and `final-status` always reports. Never add a workflow-level `paths` filter to `ci.yml`: a skipped workflow never reports the required check, and the pull request waits on it forever. The `changes` job decides instead: on a pull request that touches only files it lists as non-code (agent notes, the `Makefile`, hooks, editor settings, Dependabot config), `validate` skips and `final-status` passes. Every other path counts as a code input, so add a new file to that list only when nothing CI builds, packs, or tests reads it. Pushes to `main` and dispatches always validate.
- CI and Publish both call `validate.yml`, which packs once and then runs the Linux test shards and the platform smoke jobs in parallel. The macOS smoke job runs only in Publish. Put a new validation job in `validate.yml`; add any other new CI job to the `needs` of `final-status`, and make `final-status` fail when that job fails or is cancelled.
- The Linux suite runs in six shards on `ubuntu-24.04-arm`: five name their test classes and the sixth excludes those names, so a new class lands in the sixth. Tests run in parallel within a class too (`xunit.runner.json`, `parallelMode: all`), so a shard is bound by its runner's cores: balance shards by the summed test time of their classes on the .NET 10 consumer SDK, and when you add a class to a named shard, also exclude it from the last one. A class groups tests by topic, and a test that must not overlap another sets `DisableParallelization`.

## Releases

- Release tags have no `v` prefix: `0.4.3`, not `v0.4.3`. MinVer ignores prefixed tags.
- Pushing a tag publishes to GitHub Packages (`publish.yml`). The NuGet.org job runs only for a published GitHub Release and waits for environment approval. It does not rebuild: it publishes the packages from that tag's successful push run. Publishing is external and irreversible: push a tag or create a release only when explicitly asked.
- A version is published once. If a release goes out partly, inspect both registries and ship the next version.
