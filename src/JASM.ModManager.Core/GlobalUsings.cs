// InternalName / INameable / IModdableObject / ICategory 位于 Contracts.Entities，但它们是
// 几乎所有 Core 文件共用的词汇。全局导入该命名空间可避免仅仅为了添加 using 指令
// 而修改约 50 个文件。参见 docs/architecture.md §2（R1）。
global using JASM.ModManager.Core.Contracts.Entities;
