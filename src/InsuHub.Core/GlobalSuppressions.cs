using System.Diagnostics.CodeAnalysis;

// Pages/Public (docs/02-architecture.md §..).
// namespace.
[assembly: SuppressMessage(
    "Naming",
    "CA1716:Identifiers should not match keywords",
    Justification = "Public is the documented folder/namespace for Razor Pages public surfaces.",
    Scope = "namespace",
    Target = "~N:InsuHub.Web.Pages.Public")]
