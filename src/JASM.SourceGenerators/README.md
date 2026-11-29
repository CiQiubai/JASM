# JASM.SourceGenerators

Roslyn incremental source generator that implements `[Inject]` partial properties.

## Usage

Declare the property `partial`, give it a getter and (optionally) a setter, and mark the
containing type `partial`. Put `[Inject]` on its own line:

```csharp
public partial class MyViewModel : ObservableObject
{
	[Inject]
	public partial IGameService GameService { get; set; }

	[Inject]
	public partial ILogger<MyViewModel> Logger { get; set; }

	[Inject(AllowModification = true)]
	public partial IWindowManagerService WindowManagerService { get; set; }

	// Optional hook, called at the end of a generated constructor.
	partial void OnInjected()
	{
		// ...
	}
}
```

`ILogger<T>` comes from `Microsoft.Extensions.Logging` and is resolved from the container; use `[Inject("expr")]` when the value must come from an arbitrary expression instead.

The attribute and `InjectServiceLocator` are emitted into every consuming assembly (as `internal`
types in the `JASM.DependencyInjection` namespace), so no extra package reference is needed.

## How a value is resolved

`[Inject]` accepts either nothing (service locator) or a single string argument holding an
arbitrary C# expression. There is no mode enum.

| Declaration | Value |
| --- | --- |
| `[Inject]` on `T` | `InjectServiceLocator.Get<T>()` → `IServiceProvider.GetRequiredService<T>()` — throws when the service is not registered |
| `[Inject]` on `T?` | `InjectServiceLocator.GetOrDefault<T>()` → `IServiceProvider.GetService<T>()` — returns `null` when the service is not registered |
| `[Inject("expr")]` | `expr`, evaluated as-is |

A nullable property marks an **optional** dependency: it resolves through `GetOrDefault` and never
throws for a missing registration. `Get<T>()` carries `where T : notnull` because
`GetRequiredService<T>()` requires it — which is exactly the non-nullable case.

Both helpers come from `Microsoft.Extensions.DependencyInjection`, so the emitted file starts with
`using Microsoft.Extensions.DependencyInjection;`.

`InjectServiceLocator.Services` must be assigned once, after the DI container is built:

```csharp
Host = hostBuilder.Build();
InjectServiceLocator.Services = Host.Services;
```

## Generated property

Every `[Inject]` member is implemented with the C# `field` keyword; no `__injected_*` backing
fields are emitted.

Reference type with a setter (default — the first non-null value wins):

```csharp
public partial IGameService GameService
{
	get => field ??= global::JASM.DependencyInjection.InjectServiceLocator.Get<IGameService>();
	set
	{
		if (field is null)
		{
			field = value;
		}
	}
}
```

`[Inject(AllowModification = true)]` drops the guard so the setter always overwrites:

```csharp
	set => field = value;
```

A getter-only declaration never becomes a constructor parameter and always resolves lazily:

```csharp
	get => field ??= global::JASM.DependencyInjection.InjectServiceLocator.Get<IGameService>();
```

Value types cannot use `null`, so the guard compares against `default(T)` through
`EqualityComparer<T>.Default`:

```csharp
	get
	{
		if (global::System.Collections.Generic.EqualityComparer<int>.Default.Equals(field, default(int)))
		{
			field = global::JASM.DependencyInjection.InjectServiceLocator.Get<int>();
		}

		return field;
	}
```

## Constructor generation

Constructor injection is **opt-in**. By default every `[Inject]` property — with or without an
expression — is resolved lazily and the generator adds **no constructor at all** to the partial
type, so the implicit (or user-declared) constructor stays exactly as written.

```csharp
[Inject(ConstructorInjection = true)]
public partial IGameService GameService { get; set; }
```

When the switch is on and the property declares a setter:

| Declaration | Constructor |
| --- | --- |
| `[Inject(ConstructorInjection = true)]` on `T` | parameter `T gameService` |
| `[Inject(ConstructorInjection = true)]` on `T?` | parameter `T? gameService` |
| `[Inject("expr", ConstructorInjection = true)]` | assigned from `expr` in the body |
| getter-only | never assigned — stays lazy |

```csharp
public MyViewModel()
{
	OnInjected();
}

public MyViewModel(IGameService gameService)
{
	GameService = gameService;
	OnInjected();
}
```

| Existing constructors | Generated |
| --- | --- |
| None | `T(services…)` when at least one property opts in or the type declares `OnInjected`; nothing otherwise |
| Only a parameterless one | `T(services…) : this()` when at least one property opts in |
| Only parameterized ones | Nothing — `JASM0005` info, members resolve through the locator |
| Type is `abstract` | Nothing |

`OnInjected()` is called at the end of every generated constructor, and the generator emits
`partial void OnInjected();` unless the type already declares that definition. Declaring only the
body (`partial void OnInjected() { … }`) is enough to opt into a constructor, so the hook keeps
running. Types whose members all stay lazy and that declare no `OnInjected` at all get neither the
constructor nor the hook.

## Diagnostics

| Id | Severity | Meaning |
| --- | --- | --- |
| `JASM0001` | Error | `[Inject]` property is not `partial`. |
| `JASM0002` | Error | Containing type is not `partial`. |
| `JASM0003` | Error | Property is `static`, an indexer, or `abstract`. |
| `JASM0004` | Error | Containing type is generic or nested. |
| `JASM0005` | Info | A property opted into constructor injection, but the type declares only parameterized constructors, so locator resolution is used instead. |

## Caveats

- A generated property named after a type in scope shadows that type. Qualify the type with
  `global::` at the call site, or name the property differently (e.g. `ImageHandler` instead of
  `ImageHandlerService`).
- Field initializers cannot read instance properties (`CS0236`). Move that initialization into
  `OnInjected()`.
- Fields assigned inside `OnInjected()` cannot be `readonly`.
- When the type already declares a parameterless constructor the generated constructor chains to
  it, so `OnInjected()` only runs for the constructor the generator emits.
