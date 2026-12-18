# Publishing Editor Bar

Use [Release current version](workflows/release.yml) on `master` to create the version tag and publish the tested VSIX. The minimum Marketplace version is `5.0.0`.

[Build VSIX](workflows/build.yml) builds and tests pushes and pull requests to `master`. A successful build offers `EditorBar.vsix` as a direct download. Ordinary pushes, pull requests and default manual builds never create tags or publish.

## One-time setup

1. In [GitHub Environments](https://github.com/jiripolasek/EditorBar/settings/environments), create `marketplace`. Under **Deployment branches and tags**, select **Selected branches and tags**. Add a branch rule for `master` and a separate tag rule for `v*.*.*`.
2. Protect release tags with a [tag ruleset](https://github.com/jiripolasek/EditorBar/settings/rules). Prevent updates and deletions. If you restrict creation, allow GitHub Actions to create release tags as well as authorized maintainers.
3. In [Marketplace publisher management](https://marketplace.visualstudio.com/manage), open `jiripolasek` and configure [Trusted Publishing](https://developer.microsoft.com/blog/trusted-publishing-visual-studio-marketplace/) for both workflow filenames. Use a separate policy for each entry point.

| Policy field | Value |
| --- | --- |
| Repository owner | `jiripolasek` |
| Repository name | `EditorBar` |
| Workflow filename | `release.yml` for the manual release, `build.yml` for direct builds and tag pushes |
| Environment | `marketplace` |

Only the tag job has repository write access. Only the publish job requests an OIDC token. No personal access token is needed.

## Release the current version

1. Check that [the VSIX manifest](../src/EditorBar/source.extension.vsixmanifest) and [the generated constants](../src/EditorBar/source.extension.cs) have the intended version. Use three numeric components, for example `5.0.0`.
2. Review [the Marketplace overview](../assets/marketplace.md) and its [publish manifest](../vs-publish.json). Each local image link must match a `targetPath` in `assetFiles`.
3. Merge the changes into `master`. Open [Actions > Release current version](https://github.com/jiripolasek/EditorBar/actions/workflows/release.yml), select `master`, and choose **Run workflow**.

The workflow builds and tests the selected commit. It reads the version from the packaged VSIX, checks the minimum and creates a lightweight tag such as `v5.0.0` on that commit. If the tag exists, the release stops without moving it or publishing again.

The same run publishes its tested VSIX to [Editor Bar](https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar). Tags created with GitHub's built-in token [do not trigger another push workflow](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/trigger-a-workflow).

If publishing fails after tagging, use **Re-run failed jobs** on the original release run. This keeps the existing tag and retries the failed publish job.

## Other publishing options

- **Push a tag yourself.** A new `vX.Y.Z` tag on a commit in the history of `master` triggers publishing. The tag must match the packaged version exactly. Preview tags, tag updates and tag deletions do not publish.
- **Publish without tagging.** Open [Actions > Build VSIX](https://github.com/jiripolasek/EditorBar/actions/workflows/build.yml), select `master`, and check **Publish to the Visual Studio Marketplace**. Leave the checkbox clear for a build only.

Both options enforce the same minimum version and package checks. Publishing an existing version again can overwrite the Marketplace package.
