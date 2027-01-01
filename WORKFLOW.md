# Experimental workflow

The repository is organized around a reviewable sequence. It is a planning and testing framework, not a promise that every FBX will produce the same result.

## 1. Prepare an input

Use one binary FBX that you are allowed to inspect and process. Keep the source file outside the repository. If textures are separate, pass only the directory that contains the referenced images.

## 2. Inspect the model

The local Blender step checks the binary FBX format, mesh data, materials, orientation, armature information and available animation data. It writes an inspection report and preview data into a new output directory.

## 3. Review the report

Read `inspection/report.json`, `inspection/checks.json` and the generated preview files. Confirm the front direction, visible materials, head-bone detection and animation sampling. A report is evidence for the next decision, not an automatic approval.

## 4. Decide what the model can support

The agent should separate four cases.

- Mesh only. Plan visual presence and simple local behavior.
- Mesh with a usable head bone. Consider head tracking after manual review.
- Mesh with animation clips. Consider sampling the available clip, up to the limits documented in the Skill.
- Missing or ambiguous data. Explain the gap and request a new export or a manual decision.

## 5. Try the local experiment

Only after reviewing the report, compile and test the local runtime output. Keep the output in a new directory and do not overwrite the source FBX or an existing pet. Treat `Pet.exe` and `Portable.zip` as experimental outputs that require manual verification.

## 6. Record what was actually tested

When sharing a result, include the Windows version, Blender version, FBX version, whether textures were embedded, whether bones and clips were detected, the command used, warnings and the expected versus observed behavior. Remove private paths and personal assets from any public issue.

