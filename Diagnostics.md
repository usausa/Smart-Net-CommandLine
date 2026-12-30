# Diagnostics

| ID | Severity | Description | How to fix |
|---|---|---|---|
| SCL0001 | ❌ Error | Command type or one of its type arguments is file-local or nested in a `private` / `protected` type, so the generated registration cannot refer to it; it is not registered | Make the type visible in the assembly |
| SCL0002 | ❌ Error | Filter type or one of its type arguments is file-local, nested in a `private` / `protected` type, `internal` to another assembly, or in an assembly that is not referenced, so the generated registration cannot refer to it; it is not registered | Make the type visible to the assembly, or reference its assembly |
| SCL0003 | ❌ Error | Option property does not have a public setter that is not init-only (get-only, init-only or non-public setter), so it is not bound | Give the property a public `set` accessor |
| SCL0004 | ❌ Error | `DefaultValue` cannot be converted to the property type, so it is not used | Give a value that converts to the property type |
| SCL0005 | ⚠️ Warning | The `EnableSmartCommandLineHostingGenerator` MSBuild property value cannot be parsed, so the default (enabled) is used | Set `true` or `false` |
| SCL0006 | ❌ Error | Option name or alias is already used by another option of the same command (including base types), so it is bound to that option | Give each option a unique name and aliases |
