> **How to read this.** This is the maintainer's vision for PCEngine, word for word, and it governs what is built. AIs: read it before you choose a task. Where things stand today is in the [assessment](ASSESSMENT.md), what comes next in the [roadmap](ROADMAP.md), the course in [its plan](COURSE.md).
>
> **Decided since:**
> - The point is that a person easily *makes* cheats in games nobody has looked at. Cheats that are offered ready-made are nice, not the point.
> - The course has to be good enough to be sold: zero to hero, every subject, perfectly clear, in our own words. Its [bar](COURSE.md#the-bar) counts for every lesson.
> - Protections are taught on a guard of our own in the practice game and on programs made to be broken, not on the anti-cheat of a real game.
> - Guided Hacking's terms don't let AIs open or analyse its site, or build a course from its material. So AIs leave the site alone, whatever is said below. Open sources are listed in the course plan.
> - Real, free games are better for practice than games of our own.
> - PCEngine is for the maintainer and friends. It isn't sold.

# PCEngine — Product Vision, Engineering Mandate & Long-Term Mission

You are working on **PCEngine**, an ambitious, professional-grade Windows application for game memory analysis, reverse engineering, game modification, cheat development, debugging, and interactive education.

This document defines the identity, ambition, quality bar, and long-term direction of the project.

Read it carefully. Treat it as the product's governing vision, not a loose feature wishlist.

---

# 1. THE VISION

PCEngine must become the best possible software for understanding how games work internally and creating, testing, debugging, and maintaining modifications for them.

The ultimate objective:

**Make sophisticated game modification dramatically easier, faster, more reliable, and more accessible to both humans and AI agents, without sacrificing technical depth or control.**

A beginner should be able to create a simple modification without understanding assembly.

An intermediate user should be able to investigate memory, identify objects, understand code behavior, and build increasingly sophisticated modifications.

An expert should have access to powerful analysis, debugging, scripting, disassembly, memory inspection, engine internals, and low-level control.

An AI agent should be able to use PCEngine as an exceptionally capable technical environment, rather than merely receiving information about a game and guessing what to do.

These users must all benefit from the same underlying engine.

PCEngine should be capable of taking a user from:

1. Identifying a game and understanding its engine.
2. Discovering interesting values and objects.
3. Understanding how those values are represented and manipulated.
4. Tracing the code responsible for changing them.
5. Identifying the correct modification point.
6. Creating a modification.
7. Testing and debugging it.
8. Turning it into a reusable cheat.
9. Maintaining it across game updates.
10. Understanding WHY it works.

The application should progressively eliminate unnecessary manual work without hiding the underlying technology from people who want to understand it.

## What PCEngine is NOT

It is not:
* A Cheat Engine clone with a prettier interface.
* A basic memory scanner.
* A generic debugger.
* A disassembler with a few game-specific features.
* An AI chatbot attached to a memory editor.
* A collection of disconnected reverse-engineering utilities.
* A beginner-only educational application.

It is an integrated game reverse-engineering and modification development environment.

---

# 2. THE QUALITY BAR

The target is S+++ tier.

Do not interpret that as simply implementing hundreds of features.

It means:

* Exceptional reliability.
* Extremely polished user experience.
* Deep technical capabilities.
* Intelligent automation.
* Excellent performance.
* Strong extensibility.
* Outstanding documentation.
* Excellent human and AI workflows.
* Reproducible results.
* Comprehensive testing.
* Minimal friction between discovering something and using it.

Every major feature must be implemented properly, not superficially.

A feature that works in a demonstration but fails in real games is not finished.

A feature that requires users to understand five unrelated subsystems to accomplish one task needs reconsideration.

A feature that is technically impressive but saves nobody time needs reconsideration.

A feature that works only with one carefully selected game is not a universal feature.

Do not settle for "good enough" when the underlying architecture can support something substantially better.

---

# 3. THE COMPETITIVE OBJECTIVE

Study and understand the strengths and weaknesses of:

* Cheat Engine
* IDA Pro
* Ghidra
* Cutter / Rizin
* x64dbg
* WinDbg
* Process Hacker / System Informer
* ReClass.NET
* Guided Hacking's educational ecosystem
* Relevant game-specific reverse-engineering tools

PCEngine should aspire to outperform these tools **for the specific workflow of understanding and modifying games**.

Do not blindly attempt to replace every general-purpose capability of IDA, Ghidra, or WinDbg.

Instead, identify what they do exceptionally well, understand where they are inconvenient for game modification, and build a more integrated experience around the actual needs of game modification developers.

Examples:

* Cheat Engine excels at memory scanning. PCEngine should make discovery more intelligent and contextual.
* IDA excels at binary analysis and decompilation. PCEngine should make game-specific understanding and the transition from code discovery to a working modification much more direct.
* x64dbg excels at debugging. PCEngine should integrate debugging into the complete game modification workflow.
* Guided Hacking excels at structured education. PCEngine should provide interactive education directly inside the environment where users apply their knowledge.

Do not claim superiority without measurable evidence.

Build a competitive feature matrix and maintain it as the project develops.

---

# 4. HUMAN-FIRST AND AI-FIRST DEVELOPMENT

This is one of the most important requirements.

PCEngine must make cheat development exceptionally easy for BOTH humans and AI agents.

These are not separate products.

They must use the same underlying capabilities, analysis engine, session state, and modification infrastructure.

## Human workflow

A user should be able to:

* Search for a value.
* Identify what it represents.
* Discover its owning object.
* Understand the relevant fields.
* Find the code that modifies it.
* Understand the code.
* Create a modification.
* Test it.
* Save it as a reusable cheat.

The interface should make this workflow natural and intuitive.

Offer intelligent suggestions and automation, but never remove the ability to inspect and control what happens.

## AI workflow

PCEngine already has an MCP server. Treat this as a major strategic advantage.

Do not simply add more MCP tools.

Make the AI integration genuinely excellent.

An AI agent should be able to:

* Discover capabilities.
* Understand the currently attached game.
* Inspect the game engine and runtime.
* Search memory.
* Identify objects and structures.
* Read fields and functions.
* Inspect relevant code.
* Navigate references and call graphs.
* Understand function behavior.
* Create modifications.
* Test modifications.
* Observe the outcome.
* Diagnose failures.
* Recover from mistakes.
* Save successful results.
* Explain its findings with evidence.

The AI should not need to operate through fragile UI automation when a structured tool exists.

### Requirements for AI integration

1. Design tools around meaningful tasks, not arbitrary low-level API wrappers.
2. Provide structured results with clear types and errors.
3. Provide enough context to avoid repeated unnecessary calls.
4. Expose evidence and confidence, not unsupported guesses.
5. Maintain session and investigation state.
6. Support long-running operations and progress reporting.
7. Provide safe rollback and transaction handling.
8. Let users see what the AI did and why.
9. Require appropriate approval for consequential modifications.
10. Keep the tool interface discoverable and documented.

Build an AI workflow that can solve a real modification task efficiently, not simply describe how a human might solve it.

A useful target is:

**Human: "I want infinite health in this game."**

PCEngine should help identify the correct player health field, determine how health changes, distinguish player damage from enemy damage, identify the correct modification point, create the modification, test it, and explain the result.

The AI should be able to accomplish the same task through structured PCEngine tools.

The system must distinguish facts, hypotheses, and unverified assumptions.

---

# 5. PMod IS A CORE COMPATIBILITY BENCHMARK

Repository: https://github.com/itay2405/PMod

This is a critical part of the project.

PMod contains real, hand-developed game trainers. It is not an optional example or a source of inspiration to glance at.

**Every game supported by PMod must become a serious compatibility target for PCEngine.**

You must study the entire repository.

Do not rely solely on its README.

Inspect:

* Every game definition.
* Every trainer.
* Every cheat implementation.
* Every signature.
* Every memory structure.
* Every game-specific assumption.
* Every engine-specific implementation.
* Every helper and abstraction.
* Every test.
* Every version-specific behavior.
* The documentation explaining how individual cheats work.

The game list currently documents 90 games and 2,927 cheats. Verify the current numbers and actual contents directly from the repository rather than treating these numbers as permanent.

Reference: https://github.com/itay2405/PMod/blob/main/docs/games.md

## What PMod should teach PCEngine

For every game, understand:

* Which engine it uses.
* Which runtime it uses.
* Whether it is managed or native.
* Its executable structure.
* How relevant game objects are represented.
* How player and enemy entities are identified.
* Where important values live.
* Which functions control gameplay behavior.
* How modifications are located.
* What signatures are used.
* What happens when the game updates.
* What makes each cheat work.
* What makes each cheat potentially fail.

Understand the reasoning behind the trainers, not merely their final implementation.

## Build a PMod compatibility matrix

Create a comprehensive matrix containing every game in PMod.

For each game, track:

* Game name and executable.
* Game version tested.
* Engine and runtime.
* PCEngine engine integration.
* Classes and objects discovered.
* Important fields discovered.
* Functions and code analysis support.
* Cheat creation capabilities.
* Existing PMod cheat coverage.
* Automated verification coverage.
* Known limitations.
* Outstanding compatibility gaps.

Do not mark a game as fully supported simply because PCEngine can attach to its process.

Support must be measured by what PCEngine can actually understand and accomplish.

## The ultimate compatibility goal

For every game in PMod:

A developer should be able to use PCEngine to investigate, understand, reproduce, create, test, and maintain the relevant modifications.

Where possible, create automated regression tests that verify the same outcomes as PMod's existing live tests.

Do not blindly copy PMod trainers into PCEngine.

Use PMod as a real-world test corpus, compatibility benchmark, and source of documented domain knowledge.

Keep the repositories independently maintainable.

---

# 6. ENGINE KNOWLEDGE MUST BE EXCEPTIONAL

PCEngine must understand games at the level of the technologies used to build them.

Do not stop at identifying an engine by executable name or metadata.

Build deep, version-aware engine integrations.

Investigate and support:

### Unity
* Mono.
* IL2CPP.
* Managed assemblies.
* Metadata and type information.
* GameObjects and Components.
* Transform hierarchy.
* Fields, properties and methods.
* Collections and managed objects.
* Runtime method discovery.
* Engine-specific memory layouts.

### Unreal Engine
* UE4 and UE5.
* UObject system.
* UClass and reflection.
* AActor and UActorComponent.
* UWorld and level hierarchy.
* UProperty / FProperty.
* UFunction.
* UObject arrays and object relationships.
* Blueprint-generated classes.
* Native code and reflection.
* Engine version differences.

### Godot
* Godot 3 and 4.
* Scene trees.
* Nodes and resources.
* GDScript.
* Native extensions.
* Object relationships.
* Runtime object inspection.

### Other runtimes and engines

Investigate:
* .NET / Mono.
* Lua and LuaJIT.
* JavaScript / Electron / NW.js.
* GameMaker.
* Source Engine.
* RE Engine.
* REDengine.
* Custom C++ engines.
* Other relevant proprietary and open-source engines.

For each integration, define:

1. What can be detected automatically?
2. What can be enumerated?
3. What can be inspected?
4. What can be modified?
5. What is version-dependent?
6. What is unsupported?
7. How can the integration be tested?

Build engine adapters that share common abstractions without forcing incompatible engines into an oversimplified model.

The goal is to show users meaningful game concepts instead of making them manually interpret arbitrary memory addresses.

When possible, show:

`Player.Health`

instead of:

`0x1F00A0C8`

But always let advanced users inspect the actual underlying address and representation.

---

# 7. GAME MODIFICATION WORKFLOW

The complete workflow should be exceptionally efficient.

Think about the entire process, not just the scanner.

## Discovery

* Exact and unknown value scanning.
* Data type discovery.
* Hidden and encrypted value detection.
* Float and integer representations.
* Changed / unchanged / increased / decreased searches.
* Grouped results.
* Intelligent candidate ranking.
* Player-versus-enemy ownership.
* Automatic object association.
* Context-aware suggestions.

## Understanding

* Object and class inspection.
* Structure reconstruction.
* Field discovery.
* Pointer paths.
* Memory relationships.
* Function discovery.
* Function references.
* Call graphs.
* Disassembly.
* Pseudocode.
* Assembly.
* Register and stack inspection.
* Data flow.
* Cross-references.
* Runtime observations.

## Modification creation

* Visual modification builder.
* Lua scripting.
* Code-level modification editor.
* Templates.
* Reusable functions.
* Conditional modifications.
* Hotkeys.
* Toggle and continuous modifications.
* Player/enemy distinction.
* Custom gameplay rules.
* Multi-step modifications.

## Debugging

* Breakpoints.
* Conditional breakpoints.
* Logging.
* Stepping.
* Tracing.
* Register inspection.
* Stack inspection.
* Memory snapshots.
* Before-and-after comparisons.
* Modification history.
* Clear failure diagnostics.

## Reliability

* Transactional modifications.
* Reliable rollback.
* Signature validation.
* Version awareness.
* Safe failure behavior.
* Recovery after application crashes.
* No partially applied modifications.
* Clear compatibility warnings.

A successful modification should be reproducible, explainable, testable, and maintainable.

---

# 8. A PROFESSIONAL LEARNING ENVIRONMENT

This is a core part of PCEngine.

The learning system should take significant inspiration from:

https://guidedhacking.com/

Official YouTube channel:
https://www.youtube.com/@GuidedHacking

Study their public educational material, course structures, publicly available videos, chapter progression, learning paths, and instructional approach.

Relevant subjects include:

* Game hacking fundamentals.
* Computer architecture.
* Number systems.
* Memory editing.
* Virtual memory.
* Pointers.
* Assembly.
* Registers.
* Calling conventions.
* Stack and heap.
* Windows internals.
* Process memory.
* DLLs.
* Reverse engineering.
* Static analysis.
* Dynamic analysis.
* Debugging.
* Code injection concepts in authorized practice environments.
* Function tracing.
* Signatures and patterns.
* Structures and offsets.
* Engine-specific reverse engineering.
* Cheat development.
* Advanced modification techniques.

Use Guided Hacking as a learning-design reference, not as content to copy.

Respect copyright and licensing. Do not reproduce paid chapters, proprietary course text, transcripts, or videos. Create original explanations, examples, exercises and instructional material. Link to and embed publicly available official videos where appropriate and permitted.

## The learning experience

Do not build a generic list of articles.

Build an actual interactive curriculum.

Every lesson should ideally contain:

1. Learning objectives.
2. A clear conceptual explanation.
3. Visual demonstrations.
4. A practical exercise.
5. A task inside PCEngine.
6. Automated validation.
7. Hints.
8. A detailed explanation of the solution.
9. A knowledge check.
10. Prerequisites and next lessons.

The software should know whether the student has actually understood the subject.

For example:

A lesson about pointers should not finish because the student clicked Next.

It should finish when the student successfully identifies and follows a pointer chain in a practice environment.

## Curriculum progression

Create a serious curriculum with multiple levels.

### Level 1 — Foundations
* How games store values.
* Binary, decimal and hexadecimal.
* Data types.
* Memory addresses.
* Basic memory scanning.
* Static and dynamic addresses.

### Level 2 — Memory and Windows
* Virtual memory.
* Processes.
* Modules.
* Pointers.
* Pointer chains.
* Stack and heap.
* Memory regions.
* Windows APIs.

### Level 3 — Assembly and debugging
* x86 and x64 fundamentals.
* Registers.
* Instructions.
* Flags.
* Calling conventions.
* Function calls.
* Stack frames.
* Breakpoints.
* Debugging.

### Level 4 — Reverse engineering
* PE files.
* Imports and exports.
* Disassembly.
* Pseudocode.
* Function analysis.
* Cross-references.
* Signatures.
* Static and dynamic analysis.

### Level 5 — Modification development
* Finding the code responsible for a value.
* Understanding shared instructions.
* Identifying ownership.
* Conditional modifications.
* Building reusable cheats.
* Debugging and testing.
* Reliable restoration.

### Level 6 — Engine-specific research
* Unity.
* IL2CPP.
* Unreal.
* Godot.
* .NET.
* Lua.
* Custom C++ games.
* Other engine integrations.

### Level 7 — Advanced research
* Object reconstruction.
* Complex data structures.
* Function tracing.
* Memory analysis automation.
* Advanced debugging.
* Binary comparison.
* Engine internals.
* Advanced modification architecture.

These are starting points, not a restrictive curriculum.

Expand the curriculum significantly.

Use practical, real-world examples and free, obtainable games whenever possible.

The learning system should gradually move from controlled practice environments to actual supported single-player games.

## Make learning useful to experts too

Include advanced reference material, interactive experiments, technical documentation, and specialized exercises.

Do not force experienced users through beginner content.

Support searching, bookmarking, notes, progress tracking, prerequisites, and direct access to relevant PCEngine features.

---

# 9. THE AI KNOWLEDGE SYSTEM

PCEngine must become exceptionally understandable to AI agents.

Do not assume that increasing the MCP tool count automatically improves AI capabilities.

Build a knowledge and context system.

It should include:

* Engine documentation.
* Runtime-specific documentation.
* Game-specific research.
* Known object structures.
* Known function information.
* Verified memory layouts.
* Cheat implementation knowledge.
* Relevant code examples.
* Version-specific information.
* Known failure cases.
* Learning material.
* Tool usage documentation.

The system should distinguish:

* Verified facts.
* Observed runtime data.
* User-provided information.
* Inferred hypotheses.
* Unverified assumptions.
* Outdated knowledge.

## Game knowledge packs

Investigate a structured, version-aware knowledge format.

A game knowledge pack should be able to contain:

* Game identity.
* Executable identification.
* Engine and runtime.
* Supported versions.
* Known structures.
* Important objects.
* Fields.
* Functions.
* Code signatures.
* Relationships.
* Known modifications.
* Verification procedures.
* Research notes.
* Sources and confidence levels.

Make knowledge reusable by both humans and AI agents.

Knowledge must be easy to update and validate after a game update.

## AI assistance should be proactive

When a user attaches to a game, PCEngine should automatically gather useful context.

For example:

* Detect the engine.
* Identify the runtime.
* Discover available metadata.
* Identify known game information.
* Determine which analysis techniques are available.
* Suggest useful next steps.
* Inform the user about limitations.

Do not make users repeatedly explain the same game to their AI agent.

---

# 10. PROFESSIONAL USER EXPERIENCE

The UI must feel like a mature, premium developer application.

Take inspiration from the best aspects of:

* Visual Studio.
* IDA.
* JetBrains IDEs.
* Unreal Editor.
* Cheat Engine.
* Modern professional development environments.

Do not blindly copy their interfaces.

PCEngine needs its own coherent design language.

Requirements:

* Modern, professional dark theme.
* Excellent typography.
* Clear information hierarchy.
* Dockable and resizable panels.
* Customizable workspaces.
* Powerful command palette.
* Context menus.
* Keyboard-first workflows.
* Excellent search.
* Clear navigation.
* Rich but readable data visualization.
* Useful empty states.
* Helpful errors.
* Excellent loading and progress states.
* Consistent interaction patterns.

Avoid:
* Clutter.
* Tiny unreadable text.
* Excessive icons.
* Unnecessary dialogs.
* Inconsistent controls.
* Ambiguous terminology.
* Hidden essential functionality.
* Overly complicated workflows.

The application should be approachable for beginners while remaining powerful enough for experts.

Do not dumb down the interface. Progressive disclosure is preferable to removing advanced functionality.

---

# 11. ARCHITECTURE AND ENGINEERING

First understand the existing architecture.

Do not redesign everything simply because you prefer another technology or architecture.

Preserve working systems and extend them intelligently.

Requirements:

* Clear subsystem boundaries.
* Stable interfaces.
* Modular engine integrations.
* Well-defined data models.
* Reliable session management.
* Strong error handling.
* Thread safety.
* Efficient memory handling.
* Cancellation support.
* Structured logging.
* Deterministic tests where possible.
* Regression testing.
* Performance benchmarks.
* Documented architectural decisions.

Pay particular attention to the boundary between:
* Process and memory access.
* Engine integrations.
* Analysis and disassembly.
* Debugging.
* Modification execution.
* UI.
* AI/MCP.
* Learning and validation.

Avoid creating tightly coupled subsystems.

Do not introduce unnecessary abstractions.

Do not create abstractions that merely relocate complexity.

Every architectural decision should have a clear reason.

---

# 12. PERFORMANCE AND RELIABILITY

PCEngine may operate on games with enormous memory spaces and complex runtime behavior.

Performance matters.

Prioritize:

* Fast memory scanning.
* Efficient result storage.
* Responsive UI.
* Asynchronous long-running work.
* Low overhead when attached to games.
* Efficient analysis caching.
* Incremental updates.
* Cancellation.
* Memory usage control.
* Large result-set handling.

Do not block the UI during expensive operations.

Do not sacrifice correctness for speed.

Benchmark important operations and keep performance regressions visible.

All modifications must have a clearly defined lifecycle.

For modifications made to running games, prioritize reversible changes, validation, safe detachment, and recovery.

The target environment is Windows 10 and Windows 11, with both 32-bit and 64-bit game support where technically feasible.

---

# 13. TESTING AND VALIDATION

Testing is mandatory.

Build a comprehensive validation strategy.

### Unit tests
* Memory operations.
* Scanner behavior.
* Parsers.
* Engine adapters.
* Disassembly.
* Data structures.
* Modification logic.

### Integration tests
* Process attachment.
* Engine detection.
* Runtime discovery.
* Object inspection.
* Function analysis.
* AI/MCP tools.
* Modification lifecycle.

### Real-game tests
Use PMod as a major real-world test corpus.

Validate as many supported games as possible.

Do not claim compatibility based only on compilation or successful attachment.

### Regression tests
Every discovered bug should ideally produce a regression test.

Every modification must be tested for:
* Correct behavior.
* Correct targeting.
* Reversibility.
* Failure handling.
* Game stability.

Create a compatibility report that identifies exactly what was tested, how it was tested, and what remains unverified.

---

# 14. HOW YOU SHOULD WORK ON THIS PROJECT

You are not being asked to produce a quick prototype.

You are helping develop a serious long-term software product.

Work as a combination of:

* Principal software architect.
* Senior Windows internals engineer.
* Reverse-engineering specialist.
* Game engine specialist.
* Developer tools engineer.
* UX architect.
* Technical educator.
* Test and reliability engineer.

## Phase 1 — Deep audit

Before making major changes:

1. Inspect the complete PCEngine repository.
2. Read its existing documentation.
3. Understand its architecture.
4. Understand its UI and user workflows.
5. Inspect its tests and build process.
6. Inspect every major subsystem.
7. Identify incomplete, fragile, redundant, and poorly designed functionality.
8. Build the complete PMod compatibility inventory.
9. Inspect the PMod source code and game-specific implementations.
10. Research the relevant Guided Hacking educational material and other authoritative technical resources.

Do not rely on repository summaries.

Read actual source code.

Do not assume that documentation perfectly reflects implementation.

Verify claims.

## Phase 2 — Gap analysis

Produce:

* Current capability inventory.
* Architecture assessment.
* UX assessment.
* PMod compatibility matrix.
* Engine support matrix.
* AI capability assessment.
* Learning curriculum assessment.
* Competitive comparison.
* Performance and reliability assessment.

Identify the highest-impact gaps.

Rank them by:
* User value.
* Technical importance.
* Development effort.
* Risk.
* Dependencies.

## Phase 3 — Product architecture and roadmap

Design a realistic long-term roadmap.

Divide it into milestones.

Each milestone must have:
* Concrete deliverables.
* Technical requirements.
* Dependencies.
* Acceptance criteria.
* Automated tests.
* Real-world validation requirements.

Prioritize improvements that unlock multiple capabilities rather than isolated features.

## Phase 4 — Implementation

Once the audit and plan are established, begin implementation.

Do not spend the entire project planning.

Work in meaningful, verifiable increments.

For every task:
1. Understand the relevant existing code.
2. Identify the correct implementation location.
3. Make the change.
4. Build.
5. Test.
6. Review for regressions.
7. Update documentation.
8. Report what was actually achieved.

Do not mark incomplete functionality as complete.

Do not hide failures.

Do not replace working functionality with placeholders.

Do not make cosmetic changes and call them architectural improvements.

## Phase 5 — Continuous improvement

Maintain the roadmap and compatibility matrix as living project documents.

Continuously identify:
* Missing capabilities.
* Inefficient workflows.
* Unnecessary manual steps.
* Performance problems.
* Engine compatibility gaps.
* Learning opportunities.
* AI integration weaknesses.
* UX friction.

When an improvement has significant value, propose it and implement it when appropriate.

---

# 16. NON-NEGOTIABLE PRINCIPLES

1. Real functionality beats impressive-looking mockups.
2. Correctness beats shortcuts.
3. Integration beats disconnected features.
4. Automation should save time, not create uncertainty.
5. AI should have real capabilities, not just more tools.
6. Beginners should be able to learn without experts losing control.
7. PMod compatibility is a real engineering target.
8. Every engine integration needs documented capabilities and limitations.
9. Learning must be interactive and validated.
10. Every major feature needs tests.
11. Every modification must be safely reversible.
12. Never claim something works without evidence.
13. Do not break existing working functionality without a justified migration.
14. Never confuse a large codebase with a good product.
15. Never sacrifice professional UX for feature count.

---

# 17. YOUR FIRST ASSIGNMENT

Start by deeply understanding the project.

Do not immediately start rewriting the application or implementing random features.

I want a comprehensive but actionable initial assessment.

Deliver the following:

**A. Product understanding**
Explain what PCEngine currently is, what it does well, what it is trying to become, and what the ultimate product should look like.

**B. Architecture assessment**
Describe the existing architecture, its strengths, weaknesses, risks, and opportunities.

**C. PMod compatibility assessment**
Inspect all games and trainers. Produce a complete inventory and identify exactly what PCEngine can currently reproduce or improve.

**D. Engine support assessment**
Evaluate every existing engine integration and identify the most important missing capabilities.

**E. AI assessment**
Evaluate the current MCP server and determine how to make it substantially better for real modification development.

**F. Learning assessment**
Design the curriculum and explain how it should integrate with the actual PCEngine environment.

**G. Competitive assessment**
Compare PCEngine against Cheat Engine, IDA, Ghidra, Cutter and x64dbg for the specific purpose of game modification.

**H. Technical roadmap**
Produce a prioritized implementation roadmap with milestones and measurable acceptance criteria.

**I. Immediate priorities**
Identify the first five high-impact improvements that should be implemented.

Be critical. I would rather hear that something is badly designed than receive praise for it.

Do not invent capabilities.

Do not assume the current architecture is perfect.

Do not rewrite everything without justification.

The final goal is not to have a large application with lots of features.

The goal is to build an application that makes creating sophisticated, reliable game modifications so much easier that people genuinely prefer using PCEngine over assembling a workflow from several unrelated tools.

**Build something exceptional.**
