# Project scope

Desktop Pet Agent Skill is an experimental, open-source framework for using a trusted FBX as the starting point for a desktop-pet project.

## What this project is trying to solve

When an agent handles a 3D character repeatedly, the same questions about meshes, materials, bones, animation clips, orientation and interaction are often re-read and re-explained. This project organizes those decisions into a reusable Skill and a small local test pipeline. The intended result is fewer repeated instructions and lower Token use during planning and review.

## What an FBX means here

The FBX is a concrete model reference. It gives the agent something to inspect and reason about. It does not make the project fully automatic, and it does not grant permission to redistribute the character, textures, rig or animations.

## Current status

- Experimental prototype and theory framework.
- Early Token measurements are included as a limited experiment, not a product guarantee.
- The repository contains source, scripts and documentation. Demo characters and portable builds are intentionally excluded.
- Automatic rigging, complex mesh repair and a complete production-ready desktop pet are outside the current scope.

## Planned direction

Future work may improve inspection reports, animation capability detection, interaction planning, local runtime behavior and repeatable evaluation. Each addition should remain optional, local-first and clearly marked as experimental until it has been tested.

