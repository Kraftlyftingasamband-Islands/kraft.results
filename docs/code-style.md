# Code Style

Key `.editorconfig` rules (warnings are errors in build):
- **No `var`** — explicit types enforced (`csharp_style_var_*: error`)
- **Private fields**: `_camelCase`; static private: `s_camelCase`
- **File-scoped namespaces**
- **Braces required** on all blocks
- Centralized package versions in `Directory.Packages.props`
