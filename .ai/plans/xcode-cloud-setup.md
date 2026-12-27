# Xcode Cloud: finishing the setup

*DotWatcher + Kraken, 28 December 2026. Status: **set up and working** (1.6.14 reached TestFlight). Two checks left in step 7.*

Goal: Kraken can build iOS for TestFlight on Xcode Cloud when GitHub has no Mac free, and switch back to GitHub
Actions with one dropdown.

Tick boxes as work lands: `- [ ]` → `- [x]`.

## Where things are

| Repo | What | State |
|---|---|---|
| `skelstar/dot-watcher` | [PR #655](https://github.com/skelstar/dot-watcher/pull/655), branch `xcode-cloud-builds` into `staging`: the Xcode Cloud script, build number, workflow trigger, docs, this plan | Merged |
| `skelstar/kraken` | [PR #16](https://github.com/skelstar/kraken/pull/16), branch `xcode-cloud-builds` into `main`: the **Build on** choice | Merged, deployed as 0.15.0 |
| `skelstar/Tatooine-Configuration` | The API key settings and the workflow id (step 6) | [PR #27](https://github.com/skelstar/Tatooine-Configuration/pull/27) merged |

Background: [how it works](../../docs/ios-testflight.html#xcode-cloud),
[the phone builds plan](kraken-phone-builds.md#xcode-cloud-as-a-second-builder).

**How a build will run:** Kraken pushes a tag `xcc-ios/<version>/<id>` → Xcode Cloud starts on it →
`ci_scripts/ci_post_clone.sh` writes the LINZ key and takes the version from the tag → Xcode Cloud archives and sends
to TestFlight → Kraken follows it, tags `ios-v<version>`, and deletes the start tag.

## 1. Mac: the package file

Xcode Cloud doesn't resolve Swift packages itself, so `Package.resolved` has to be in git.

```bash
git fetch origin
git switch xcode-cloud-builds
open ios/DotWatcher/DotWatcher.xcodeproj
```

In Xcode, let the packages resolve, then **build once** (this is the first time the branch is compiled). Then:

```bash
git add -f ios/DotWatcher/DotWatcher.xcodeproj/project.xcworkspace/xcshareddata/swiftpm/Package.resolved
git commit -m "iOS: commit Package.resolved for Xcode Cloud"
git push
```

`-f` is needed because `.gitignore` skips `*.xcworkspace/`. Commit the file again whenever a package changes.

- [x] The app builds on the branch
- [x] `Package.resolved` is pushed

## 2. Mac: the Xcode Cloud workflow

Xcode → **Integrate → Create Workflow**. Give Apple access to the GitHub repo when it asks.

| Setting | Value |
|---|---|
| Environment | Xcode 27 |
| Environment variable | `LINZ_API_KEY`, marked **secret** (the value is in your local `Config/Secrets.xcconfig`) |
| Start condition | **Tag Changes**, tags beginning with `xcc-ios/`. Remove the default branch condition |
| Action | **Archive** (iOS, scheme `DotWatcher`) |
| Post-action | **TestFlight Internal Testing** |

If Xcode Cloud wants a first build to finish the setup, start it on `xcode-cloud-builds`. With no `xcc-ios` tag it uses
the project's version, so TestFlight may refuse the upload if that version is already approved. The archive is what
matters.

- [x] Workflow created
- [x] Xcode 27 is offered (not confirmed from Apple's docs)

## 3. App Store Connect: the next build number

App Store Connect → DotWatcher → **Xcode Cloud → Settings → Build Number** → set the next number to **3000**.

Xcode Cloud numbers its own builds. GitHub uses the commit count (about 1,700 now), so 3000 is safely above every
upload so far.

- [x] Next build number set

## 4. App Store Connect: an API key for Kraken

**Users and Access → Integrations → App Store Connect API → Team Keys** → new key. Role **Developer** should be enough
to read builds (not confirmed; if Kraken reports 401 or 403, use a higher role). Note the **Key ID** and **Issuer ID**,
and download the `.p8` (Apple lets you once). Make a new key rather than reusing the GitHub one, so either can be
revoked alone.

The key never goes in git or a chat.

- [x] Key made

## 5. Merge and deploy Kraken

Merge [kraken#16](https://github.com/skelstar/kraken/pull/16). Then in Kraken: refresh the `kraken` project and deploy
the new release. Nothing looks different until step 6.

- [x] Kraken running the new release

## 6. Configure Kraken

**a. The Secret**, from a machine with `kubectl` access to Tatooine:

```bash
kubectl create secret generic kraken-asc --namespace=kraken \
  --from-literal=ASC_KEY_ID=<key id> \
  --from-literal=ASC_ISSUER_ID=<issuer id> \
  --from-file=ASC_KEY_P8=<path to AuthKey_XXXX.p8>
```

**b. A PR in `Tatooine-Configuration`.** In `deployments/kraken/k8s/deployment.yaml`, add to `env:`:

```yaml
            # Xcode Cloud phone builds (App Store Connect API). Without the Secret, only GitHub Actions is offered.
            - name: ASC_KEY_ID
              valueFrom: { secretKeyRef: { name: kraken-asc, key: ASC_KEY_ID, optional: true } }
            - name: ASC_ISSUER_ID
              valueFrom: { secretKeyRef: { name: kraken-asc, key: ASC_ISSUER_ID, optional: true } }
            - name: ASC_KEY_P8
              valueFrom: { secretKeyRef: { name: kraken-asc, key: ASC_KEY_P8, optional: true } }
```

In `deployments/kraken/k8s/projects.yaml`, under dot-watcher's `- platform: ios` entry (same indent as `versionFile`):

```yaml
        xcodeCloud:
          workflowId: <workflow id>
          requiredFiles:
            - ios/DotWatcher/ci_scripts/ci_post_clone.sh
            - ios/DotWatcher/DotWatcher.xcodeproj/project.xcworkspace/xcshareddata/swiftpm/Package.resolved
          # Optional, for a link from Kraken: the Xcode Cloud builds page, without a build id
          # buildsUrl: https://appstoreconnect.apple.com/teams/<team>/apps/<app>/ci/builds
```

The **workflow id** should be the last part of the workflow's URL in App Store Connect (Xcode Cloud → Manage
Workflows → the workflow).

In `deployments/kraken/k8s/kustomization.yaml`, add `kraken/kraken-asc` to the comment listing the hand-made Secrets.

Merging it restarts Kraken. The **Build on** dropdown then appears on the iOS build form.

- [x] Secret created
- [x] Config PR merged

## 7. Trial build, then merge dot-watcher

In Kraken: dot-watcher → New TestFlight build → branch `xcode-cloud-builds` (PR #655) → **Build on: Xcode Cloud** →
a version not used before. This is a real upload, built against the Production server.

- [x] The build reaches TestFlight
- [ ] Its build number matches the one Kraken shows (3000 or so, not a commit count)
- [ ] The map isn't blank (the LINZ key arrived)
- [x] Kraken tagged `ios-v<version>` and the `xcc-ios/…` tag is gone
- [x] Merge [dot-watcher#655](https://github.com/skelstar/dot-watcher/pull/655)

## If something goes wrong

| Kraken says | Look at |
|---|---|
| "didn't start a build" for the tag | The workflow's start condition (step 2), and the workflow id (step 6) |
| App Store Connect answered 401 or 403 | Key ID, issuer ID, the `.p8`, the key's role (step 4) |
| Xcode Cloud is greyed out on the form | Kraken has no key: the Secret, then restart the pod |
| "isn't set up for Xcode Cloud" | The branch lacks the script or `Package.resolved`: merge `staging` into it |
| The build failed | Its log in App Store Connect |

**To stop using it:** pick **GitHub Actions** on the form. To remove it altogether, delete `xcodeCloud` from
`projects.yaml`.

## Know before relying on it

- **It has only run against fakes.** Kraken has never called the real App Store Connect API.
- **A failed TestFlight step might show as success.** Apple doesn't say whether the post-action fails the build. Check
  TestFlight until you've seen a failure reported correctly.
- **Going back to GitHub:** after an Xcode Cloud upload of a version, use a new version. GitHub's build numbers are
  lower, so TestFlight would refuse the same one.
- **`ios-v*` tags no longer start a GitHub build** once #655 is merged. Kraken adds them itself.
- **Screenshots** (`ios-preview.yml`) stay on GitHub and can still wait for a Mac.
- **Cost:** 25 compute hours a month are included; a build is about 6 minutes on GitHub, so expect plenty of room.
