# Examples

This public repository does not redistribute the original demo FBX files. They are kept in the local preview package while their redistribution terms are being confirmed.

The generator in this directory creates two original, simple test models with Blender. It is useful for checking the inspection path without using a private character asset.

From a Blender Python environment, run:

```powershell
blender --background --factory-startup --python .\examples\create_examples.py -- .\examples\generated
```

Then try one generated binary FBX with the experimental build entry point:

```powershell
& .\desktop-pet-agent\scripts\make.ps1 -Model .\examples\generated\Sprout.fbx -Output .\examples\generated\sprout-output
```

Review the JSON reports and preview images before treating the result as useful. The example is a test input, not a claim that every FBX will work the same way.
