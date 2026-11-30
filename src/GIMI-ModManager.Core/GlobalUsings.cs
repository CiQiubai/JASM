// InternalName / INameable / IModdableObject / ICategory live in Contracts.Entities but are the
// shared vocabulary of nearly every Core file. Importing the namespace globally avoids editing
// ~50 files just to add a using directive. See docs/architecture.md §2 (R1).
global using GIMI_ModManager.Core.Contracts.Entities;
