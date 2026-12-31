---
name: release
description: "Release headless-sdk: pick the version, push its tag to GitHub Packages, publish the GitHub Release to NuGet.org, and verify all six packages. Use to cut, publish, or recover an SDK release."
---

# Release headless-sdk

Publish one version of the six `Headless.NET.Sdk*` packages from a commit on `main`. Pushing the tag publishes to GitHub Packages, then publishing a GitHub Release sends those same packages to NuGet.org. **Done** when every requested feed serves the new version, or the run stops at a named blocker.

Read [CI and releases](../../../docs/contributing/ci-and-releases.md#releases) first. It owns how `publish.yml` works.

## Boundaries

- **Publishing needs a live request.** Start only when the owner asks for this release, or when a standing grant in the active instructions covers it. When the request or grant covers GitHub Packages only, skip Step 4 and leave the GitHub Release as a draft.
- **Release the commit, not the checkout.** Read every claim about what ships from the release commit (`git show <sha>:<path>`).
- **Stop instead of forcing.** Never move or reuse a tag that published anything, delete a published version, change a secret or environment, bypass a required check, or choose `1.0.0` yourself.
- **The notes are public.** Never name a private repository, a consumer app, or a local path in them.

## Step 1: Choose the commit and version

1. Run `git fetch --tags origin`. `SHA` is `git rev-parse origin/main` unless the owner names another commit, and `PREV` is the newest tag. Tags have no `v` prefix, because MinVer ignores one that does.
2. Read every check on `SHA`: `gh api repos/xshaheen/headless-sdk/commits/$SHA/check-runs --paginate --jq '.check_runs[] | [.name, .status, .conclusion] | @tsv'`. `Final status` must be there with `success`, and every other check must be `success` or `skipped`. Just after a merge the list can be empty or incomplete, so wait for it in the background.
3. Read `git diff $PREV..$SHA -- src/ README.md docs/llms/ Directory.Build.props Directory.Build.targets THIRD-PARTY-NOTICES.txt logo.png` against the README's **Support contract**. Before 1.0, a break or a new feature raises the minor version, and anything else raises the patch. A break includes a build that passed and now fails: a stricter severity, a new banned API, a removed property, or a changed default.

**Stop if** a check failed or nothing that ships changed.

## Step 2: Write the notes

No tool drafts them. Follow the shape of the previous release (`gh release view $PREV --json body --jq .body`): a short summary, then the breaking changes with the property or edit that restores the old behavior, then features, fixes, and dependency updates. Give each entry its pull request number. Pin documentation links to the new tag, not `main`.

## Step 3: Publish to GitHub Packages

1. State the commit, version, and feeds, then push the tag: `git tag "$VERSION" "$SHA" && git push origin "$VERSION"`.
2. Save the notes as a draft: `gh release create "$VERSION" --draft --verify-tag --title "$VERSION" --notes-file <file>`.
3. Find the run with `gh run list --workflow publish.yml --event push --branch "$VERSION" --json databaseId,status`, and wait for it in a background command: `gh run watch <id> --exit-status --interval 30`. It tests on Linux, Windows, and macOS before it pushes.

**Stop if** the run failed.

## Step 4: Publish to NuGet.org

1. After the tag's run succeeds, run `gh release edit "$VERSION" --draft=false --latest`.
2. Find the new run with `gh run list --workflow publish.yml --event release --branch "$VERSION" --json databaseId,status`. It waits at the `NuGet Release` gate.
3. Read the gate: `gh api repos/xshaheen/headless-sdk/actions/runs/<id>/pending_deployments --jq '.[] | [.environment.id, .environment.name, .current_user_can_approve] | @tsv'`.
4. Approve it by id: `gh api -X POST repos/xshaheen/headless-sdk/actions/runs/<id>/pending_deployments -F 'environment_ids[]=<environment id>' -f state=approved -f comment="Release $VERSION"`. Then wait for the run in the background, as in Step 3.

**Stop if** this account cannot approve the gate. Report it and leave the run waiting.

## Step 5: Verify

- **GitHub Packages:** each of the six package IDs under `src/` lists the version: `gh api users/xshaheen/packages/nuget/<id>/versions --jq '.[].name'`. Check all six, because the workflow pushes them one at a time. A 403 means the token lacks `read:packages`, so report the feed as not verified.
- **NuGet.org:** when Step 4 ran, each of the six package IDs under `src/` lists the version at `https://api.nuget.org/v3-flatcontainer/<lowercase id>/index.json`. Indexing can take several minutes, so check again in the background before you call one missing.
- **Restore:** outside this repository, build a scratch project whose `global.json` pins `Headless.NET.Sdk` to `$VERSION` under `msbuild-sdks`, from a feed this release reached. A 401 or 403 from GitHub Packages means the credential is missing, so report the restore as not verified.

## When it fails

Read the failed job's log first.

- **A runner or network fault before any push:** run `gh run rerun <id> --failed` once. A second failure is a real one.
- **A code fault, with nothing pushed:** first delete the draft (`gh release delete "$VERSION" --yes`) and the tag on the remote and locally (`git push origin ":refs/tags/$VERSION"`, `git tag -d "$VERSION"`). Then fix it through a normal pull request and repeat from Step 1. While the failed tag exists, Step 1 compares against the failed version and misses its changes.
- **Any package was pushed, or you cannot tell:** the version is spent. The feeds cannot publish six packages as one unit, so fix the cause and release the next version.

## Report

Give the version and the contract change that set it, the commit, the release link, and what Step 5 proved for each feed. List each break with its fix. Upgrading a consumer is separate work, so change none here.
