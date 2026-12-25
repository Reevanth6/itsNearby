import type { ReactNode } from "react";
import { ProviderLocaleProvider } from "@/components/provider/ProviderLocale";
import { StandeeSiteProvider } from "@/components/provider/standee/StandeeSite";
import { standeeSite } from "@/lib/standee-site";

// The provider dashboard's pages share their language (ST-053 slice b; design §17.3, §20 U1).
export default function ProviderLayout({ children }: { children: ReactNode }) {
  return (
    <StandeeSiteProvider site={standeeSite()}>
      <ProviderLocaleProvider>{children}</ProviderLocaleProvider>
    </StandeeSiteProvider>
  );
}
