# Code style

Applies to every C# file, except `*.Generated.cs` files, which are never formatted or edited by hand.

The root `.editorconfig` enforces what an analyzer can check (layout, `var`, naming, namespaces); the rest
of this page is checked in review.

## Layout

- File-scoped namespaces that follow the folders.
- `using` directives at the top, `System.*` first, then alphabetical.
- 4 spaces, UTF-8 without BOM, no trailing whitespace, final newline. The repository stores LF; git's
  `autocrlf` handles the working copy.
- Allman braces.
- One attribute per line, `[Automatic]` first, then the kind attribute, then the others.
- Do not compress code to save lines: clarity comes before line count.

### `if` without braces

A single statement may go without braces. It stays on the condition's line only when the condition is short;
otherwise it goes on the next line. Several guards read better than one long condition.

```csharp
if (item == null) return;

if (!character.Has<Hands>() || !character.Has<Inventory>())
    return;

// rather than one condition spanning three lines
if (localPlayer == null) return;
if (!localPlayer.Alive) return;
```

### Wrapping

Operators start the continuation line; only commas end a line. An expression body stays on the declaration's
line when it fits, otherwise `=>` starts the next line.

```csharp
var canFire = gun.BulletLeft > 0
    && gameTime.TotalGameTime > gun.LastFire + gun.FireCooldown;

public bool IsEmpty
    => _items.Count == 0 && _pending.Count == 0;
```

## Naming

| Symbol                                    | Style        |
| ----------------------------------------- | ------------ |
| Private field                             | `_camelCase` |
| Constant, `static readonly` private field | `PascalCase` |
| Public field, property, method, type      | `PascalCase` |
| Positional record parameter               | `PascalCase` |
| Local, parameter                          | `camelCase`  |

- Names are long, descriptive, correctly spelled English.
- Access modifiers are always written (`private` included).

## Types

- `var` only when the right side shows the type (`new`, a cast). Everything else, built-in types, method
  results and `out` variables included, has its type written.

  ```csharp
  var body = new Body(world);
  int count = items.Count;
  Entity holder = FindHolder(item);
  if (_byNetId.TryGetValue(netId, out Entity entity)) ...
  ```

- `[]` for collections; target-typed `new()` for fields and properties whose type is declared.
- `record` only when the data is compared by value, never for the shorter syntax. Otherwise a `readonly struct`
  (small data, no identity) or a `sealed class` (null means "none", or the reference is shared or mutated).
- A small mutable state holder is a struct kept in a field and passed by `ref` or `in`, never copied.
- Structs use fields, not auto-properties without a body: `public TimeSpan LastFire;`, not
  `public TimeSpan LastFire { get; set; }`. Positional parameters of a `record struct` are not concerned.
- `required` + `init` for data models.

## Expressions

- Null checks are `== null` and `!= null`. `is null` and `is not null` only inside an operator definition,
  where `==` would call itself.
- A property pattern is for testing a property, never only for a null check.

  ```csharp
  if (player != null) ...                       // not: player is { }
  if (_playerService.LocalPlayer is { Alive: true } player) ...
  ```

- No ternary inside a ternary.
- At most one `??` per expression, and never mixed with a ternary (`a ? b : c ?? d`, `a ?? b ? c : d`).

## Comments

Comments are optional and rare: needing one usually means the code is too complex. A comment says **why**
(the use case, why a check exists for a specific situation), never **how**. Comments are in English.

XML documentation:

- A `<summary>` only when it adds something the name does not already say.
- Never on one line:

  ```csharp
  /// <summary>
  /// Kept on clients too, so a late packet for a despawned entity is dropped instead of respawning it.
  /// </summary>
  ```

- Short, except a "how to …" summary that comes with an `<example><code>`.
- Keywords use `<see langword="true"/>`, never `<i>true</i>`.

## Regions

Required in big classes (more than about 150 lines), optional elsewhere. Only these names, in this order:

```csharp
#region Properties & Variables
#region Constructor & Destructor
#region Methods
#region Handlers
#region Nested
```
