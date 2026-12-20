import { Suspense } from "react";
import { Onboarding } from "@/components/provider/onboarding/Onboarding";

// SCR-WP-02, create or claim a business (ST-053 slice f). The step is read from the URL.
export default function OnboardingPage() {
  return (
    <Suspense>
      <Onboarding />
    </Suspense>
  );
}
