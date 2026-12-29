# FaceDetector

Open source face library (MIT), for any project. C# on .NET 10, no packages, no network. Read `README.md` first.

- `src/WindowsModel.cs` runs a model with Windows.AI.MachineLearning through raw COM. `FaceEngine` finds and describes faces,
  `Grouping` clusters, `PeopleBook` holds people and what was validated, `Vault` encrypts.
- `models` is a separate assembly because it is large and rarely changes.
- `tests` is one console program. People are random points with noise. **Never add photos, faces or names of real people.**
- `build.ps1` tests and leaves `artifacts\FaceDetector.zip` and its SHA-256. `-To <folder>` also copies the library to another project.

Releases:
- Set the same `<Version>` in both projects, commit, push and run `build.ps1`.
- Publish a `v1.2.0` release with `FaceDetector.zip`. Its notes are always `RELEASE.md` with `{VERSION}`, `{HASH}` and `{CHANGES}` filled in: whoever opens a version must find there how to download, check and use it. Try its steps first.
- The file is always called `FaceDetector.zip`: the `releases/latest/download/` address depends on it.
- Projects fix a version by its hash, so a published version is never changed or deleted: publish a new one.

Rules:
- What the person validated, rejected or separated is never changed by `Group`. Suggest, never decide.
- A new model needs a new `Faceprint.Model`: faceprints of two models can't be compared.
- The limits in `Grouping` and `PeopleBook` were checked on a real library. Don't change them without measuring again.
- Any third-party model must allow commercial use and be listed in `THIRD-PARTY-NOTICES.md`.
- Comments in Spanish, identifiers and commits in English. No attribution lines in commits. Commit only when asked.
