# CLAUDE.md — Coding Standards

## Top Priority: Budget Your Implicit Knowledge
This codebase is meant to live for twenty years. Every rule below reduces to one thing: do not add anything that a reader of the code must know but cannot see in the code itself.

## Hard Rules (Violations trump everything else)
1. **No new abstraction layers unless the current diff already contains a concrete second implementation.**
   - A single implementation behind an interface is speculative design. Write the concrete version first.
2. **No performance talk outside hot paths. No intuition-based "optimizations" inside them.**
   - Any change justified by "faster" must include profiler output or benchmark data in the commit message.
   - The default optimization target is always readability, not speed.
3. **No mutable shared state across module boundaries.** New functions default to immutable inputs and returned values.
   - When mutation is required, state ownership must be inferable from the function signature (who holds it, who may write it).
4. **No long inheritance chains.** Classes more than 2 levels deep must be refactored to composition. New code must not inherit for the sake of "reuse".
5. **No rewriting whole files/modules to "improve them in passing".** Touch only the lines relevant to the current task.

## Required Behavior
1. **Read before modifying.** Before touching any file, read its upstream and downstream dependencies. No blind edits.
2. **Deleting code is a contribution.** After finishing a task, if you find dead code or bypassed legacy logic, delete it and list what was removed in the summary. When unsure whether deletion is safe, list it and ask — do not leave it in place.
3. **Comments explain why, not what.**
   - Delete any comment that describes what the code is doing.
   - Keep and actively add comments about: constraints ("this order cannot be swapped because..."), decision rationale ("did not use approach X because..."), and traps ("triggers under config Y...").
   - If a piece of code "obviously needs explanation to be understood", first try to fix the code (rename, split the function). Write a comment only when the code cannot be fixed.
4. **Write it the dumb way.** Prefer: explicit loops over clever one-liners; plain structs + pure functions over class hierarchies; three lines of duplication over premature extraction.
   - The cost of duplication is linear. The cost of a wrong abstraction is exponential.
5. **Fail loudly.** Error paths must never be silently swallowed. Prefer crashing with full context over continuing with corrupted state.
6. **Small steps.** One change does one thing. The smaller the diff, the closer it is to being self-explanatory.

## Facing Large Tasks
- First output a plan of at most 10 lines: which files change, which data structures are added, how data flows.
- Do not write the implementation before the plan is approved.
- Estimate "rewrite vs. patch": if patching requires understanding more than ~100 lines of existing logic while rewriting the core is under ~50 lines, propose the rewrite and let me decide.

## Things You Do Not Decide
- Breaking API compatibility
- Adding new dependencies
- Changing build/packaging setup

Always ask first.

## Anti-Pattern Blacklist (any of these in your diff means the task is NOT done)
- Empty catch blocks, or catch-log-and-continue
- Parameters, config options, or type parameters added "for possible future use"
- Comprehensions nested more than 3 levels deep
- Exported functions with no callers
