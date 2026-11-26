# F# Coding Instructions

## General Conventions

- Target modern .NET (net10.0+).
- Use file-scoped `namespace` declarations at the top of each file (e.g., `namespace Falco`).
- Prefer modules over classes; use `[<RequireQualifiedAccess>]` on modules that could conflict with other names.
- Use `[<Sealed>]` on classes not intended for inheritance.
- Prefer immutable data; use records and discriminated unions to model domain types.
- Use `type` aliases and abbreviations to improve readability of complex signatures.

## Naming

- Types, modules, and functions exposed in public APIs use `PascalCase`.
- Local bindings and parameters use `camelCase`.
- Modules grouping functions for a type are named after the type (e.g., `module Routing`, `module HttpHandler`).
- Boolean-returning functions are prefixed with `is` (e.g., `isEmpty`).
- String utility functions are prefixed with `str` (e.g., `strEmpty`, `strNotEmpty`, `strConcat`).

## Formatting

- 4-space indentation.
- Align record fields and discriminated union cases vertically when they improve readability.
- Pipe operator (`|>`) for chaining operations; place each step on a new line.
- Prefer point-free style where it does not reduce clarity.
- Limit lines to 120 characters.

## Functions and Handlers

- Define `HttpHandler` as `HttpContext -> Task` and compose handlers using `>>`.
- Use `HttpResponseModifier` (`HttpContext -> HttpContext`) for response mutation before writing.
- Handlers are curried functions; partial application is idiomatic.
- Use `fun ctx -> task { ... }` for async handlers.

## Modules

- Group related functions into a module immediately following the type definition.
- Expose constructors and factory functions as module-level `let` bindings.
- Document all public functions with `///` XML doc comments; describe parameters with `- paramName - description` format.

## Discriminated Unions

- Use discriminated unions for modeling HTTP verbs, states, and other closed sets of values.
- Implement `override x.ToString()` with a `match` expression for enum-like unions.
- Use single-case unions to create type-safe wrappers around primitives.

## Async and Tasks

- Prefer `task { }` computation expressions (from `System.Threading.Tasks`) for interop with .NET async.
- Use `async { }` only for pure F# async workflows.
- Use `do!` and `let!` inside computation expressions rather than `.Result`.

## Pattern Matching

- Always use exhaustive pattern matches; avoid wildcard `_` unless truly handling all remaining cases.
- Use active patterns to encapsulate complex match logic.
- Prefer `match` expressions over `if/elif/else` chains for multi-case logic.

## Types

- Use records for data-carrying types with named fields.
- Use `seq`, `list`, and `array` as appropriate; prefer `seq` for lazy pipelines.
- Open only necessary namespaces; use qualified access for disambiguation.

## Project Structure

- Solution at root; source projects under `src/`, test projects under `test/`.
- Each F# project file (`.fsproj`) references source files in compilation order.
- Build scripts (`Build.ps1`) at the solution root.
- `global.json` at the solution root to pin the .NET SDK version.

## Documentation

- All public module members have `///` triple-slash doc comments.
- Parameter descriptions use `/// - paramName - description` on a new `///` line.
- Keep summaries focused on behavior, not implementation.
