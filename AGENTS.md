# KeepWarm development

Use English for code, tests, UI and documentation. Target .NET 10. Run commands from the repository root.
Work in feature/* branches, merge into main, and release deliberately with an annotated SemVer tag.
Run the verification steps in README.md locally. Do not add GitHub Actions.

- Keep one handwritten C# type per file, file-scoped namespaces, four spaces, Allman braces,
  constructors and methods before constants and fields. Name non-obvious literals.
- Document every production type, including internal and nested types, and every public,
  internal or protected internal member. Give parameters nonempty descriptions by their exact
  declared names. Use inherited documentation for inherited contracts. Align XML comments,
  respect the editor width, and put paired tags and content on separate lines.
- Keep shared Roslyn checks in src/Analyzers. Test projects skip XML checks only.
  Run build/Verify-Rules.ps1 after build rule changes. Include a passing example and an
  intentional violation at a known source line for each new diagnostic.
- Group domain types by responsibility. Preserve contracts and namespaces on folder-only moves.
  Give distinct business concepts separate validated types, even with identical storage.
  Review parameters, results, properties, collection items and dictionary keys in Abstractions.
  Use named result types for public methods and properties. This includes results inside
  tasks, arrays and collections. Keep tuples local to implementation details.
  Keep primitive counts, switches and technical values. Convert wire values at the boundary.
  Use typed IDs and immutable snapshots. Deep-copy caller-owned buffers at the boundary.
  Validate action, identity, version and draft together before mutating state. Account
  for default structs and record copies. Keep JSON, SQL and host services out of Models
  and Logic. Use the injected TimeProvider for time, delays, timers and deadlines.
- Resolve application interfaces in routes. Inject service interfaces and required IOptions<T>.
  Check service lookups in factories and tests too. Project nested response fields
  explicitly, including results hidden behind object or async helpers.
  Read raw configuration only at composition. Validate at startup. Guard mandatory loggers
  with ArgumentNullException.ThrowIfNull before use. Never substitute a null logger.
- Do not commit credentials, hashes, local settings, private targets or generated output.
  Never enable loopback targets outside isolated tests.
- Run ./build/Clean.ps1 and ./build/Clean.ps1 -Apply after each completed implementation stage.
  Keep cleanup manual. Restore packages before rebuilding.
