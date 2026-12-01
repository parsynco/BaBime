import { useEffect, useState } from "react";

export type TenantBranding = {
  code: string;
  displayName: string;
  logoUrl: string | null;
  primaryColor: string;
  secondaryColor: string;
  supportPhone: string | null;
};

export const platformBranding: TenantBranding = {
  code: "babimeh",
  displayName: "بابیمه",
  logoUrl: null,
  primaryColor: "#0F6F5C",
  secondaryColor: "#F2B544",
  supportPhone: null,
};

/**
* tenant API.
*.
 */
export async function fetchTenantBranding(
  code?: string,
  signal?: AbortSignal,
): Promise<TenantBranding> {
  const query = code ? `?code=${encodeURIComponent(code)}` : "";
  const response = await fetch(`/api/v1/public/tenant${query}`, {
    headers: { Accept: "application/json" },
    signal,
  });

  if (!response.ok) {
    throw new Error(`Tenant branding request failed: ${response.status}`);
  }

  return (await response.json()) as TenantBranding;
}

export function applyTenantBranding(branding: TenantBranding): void {
  const root = document.documentElement;
  root.style.setProperty("--brand-primary", branding.primaryColor);
  root.style.setProperty("--brand-secondary", branding.secondaryColor);
  document.title = `${branding.displayName} | بابیمه`;
}

export function useTenantBranding(code?: string): TenantBranding {
  const [branding, setBranding] = useState<TenantBranding>(platformBranding);

  useEffect(() => {
    const controller = new AbortController();

    fetchTenantBranding(code, controller.signal)
      .then((tenant) => {
        setBranding(tenant);
        applyTenantBranding(tenant);
      })
      .catch((error: unknown) => {
        if (!(error instanceof DOMException && error.name === "AbortError")) {
          console.warn("Tenant branding fallback to platform brand.", error);
        }
      });

    return () => controller.abort();
  }, [code]);

  return branding;
}
