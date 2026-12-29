# FaceDetector

Face library for Rollkeeper. C# on .NET 10, no packages, no network. Read `README.md` first.

- `src/WindowsModel.cs` runs a model with Windows.AI.MachineLearning through raw COM. `FaceEngine` finds and describes faces,
  `Grouping` clusters, `PeopleBook` holds people and what was validated, `Vault` encrypts.
- `models` is a separate assembly because it is large and rarely changes.
- `tests` is one console program. People are random points with noise. **Never add photos, faces or names of real people.**
- `build.ps1` tests and copies the result to `..\Rollkeeper\lib`. Rollkeeper only uses that copy.

Rules:
- What the person validated, rejected or separated is never changed by `Group`. Suggest, never decide.
- A new model needs a new `Faceprint.Model`: faceprints of two models can't be compared.
- The limits in `Grouping` and `PeopleBook` were checked on a real library. Don't change them without measuring again.
- Any third-party model must allow commercial use and be listed in `THIRD-PARTY-NOTICES.md`.
- Comments in Spanish, identifiers and commits in English. No attribution lines in commits. Commit only when asked.
