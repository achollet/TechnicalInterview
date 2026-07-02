# Shop.Core

A small e-commerce library: products, carts, totals and inventory management.

## Projects

- `src/Shop.Core` — the library (single file `Shop.cs` for easy reading)
- `tests/Shop.Core.Tests` — xUnit tests

## Build & test

```bash
dotnet build
dotnet test
```

## Code review exercise

You are reviewing a pull request that adds a **discount engine** and a **checkout flow with stock reservation** to this library.

- The PR is the diff between `main` and `feature/1042-discount-engine-and-checkout`.
- Review it as you would review a teammate's PR: point out anything you would comment on, from small style issues to design and correctness problems.
- The code compiles and all tests pass — that doesn't mean everything is fine.
