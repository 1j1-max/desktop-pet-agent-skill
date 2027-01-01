# Project status

This repository is an early public experiment. The main deliverable is the reasoning framework and the Skill instructions that help an agent work with an FBX-based desktop-pet idea while keeping repeated context and Token use under control.

## What exists now

- A reusable Skill entry point in `desktop-pet-agent/SKILL.md`
- Local FBX inspection and conversion scripts for controlled experiments
- A small Windows runtime draft for testing mesh display and offline behaviors
- A Token comparison from one fixed parameter-selection test
- Public examples that generate original, simple FBX files locally with Blender

## What is still a design goal

- Reliable support for a wider range of FBX exports
- Better reporting of skeletons, animation clips, materials, and missing prerequisites
- A clearer handoff from model inspection to animation and desktop interaction design
- More measured tests across models and agents
- A stable, documented desktop runtime

Automatic rigging, complex retopology repair, production-ready physics, and a complete commercial desktop-pet product are outside the current scope.

## Current interpretation of the Token result

The early 54.6% reduction was measured on one fixed set of parameter-selection prompts. It is evidence for the direction of the framework, not a promise about every model, agent, workflow, or cloud bill.
