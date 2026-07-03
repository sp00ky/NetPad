# Project Instructions

Don't use many words when few will do.

## NetPad Implementation Guidance

- Reuse existing NetPad functionality wherever practical before adding Avalonia-specific implementations.
- Prefer wiring Avalonia to existing NetPad services, runtime paths, data-connection flows, script execution, output handling, and configuration models instead of duplicating behavior.
- When building Avalonia UI behavior, copy the existing NetPad app (`NetPad.Apps.App`) where it makes sense, especially for user-facing workflows, defaults, terminology, and result semantics.
- If Avalonia needs a temporary prototype implementation, keep it isolated and replace it with the existing NetPad implementation path once the dependency or UI bridge is available.
