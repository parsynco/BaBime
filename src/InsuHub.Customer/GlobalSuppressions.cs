using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage(
    "Naming",
    "CA1716:Identifiers should not match keywords",
    Justification = "Public is the documented folder/namespace for Razor Pages public surfaces.",
    Scope = "namespace",
    Target = "~N:InsuHub.Customer.Pages.Public")]
