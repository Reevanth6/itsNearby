import type { ReactNode } from "react";
import { StaffMenu } from "@/components/admin/StaffMenu";
import { ForOnePerson } from "@/components/ForOnePerson";
import { ConsentsSheetHost } from "@/components/signin/ConsentsSheetHost";

// The staff console's frame (ST-097 slice 6), in English as all of it (UX M1): its menu beside each
// page. Every page keeps its own `<main>`; the cards come from the pages' shape (globals.css).
export default function AdminLayout({ children }: { children: ReactNode }) {
  return (
    <ConsentsSheetHost locale="en">
      <div className="staff">
        <StaffMenu />
        <ForOnePerson>{children}</ForOnePerson>
      </div>
    </ConsentsSheetHost>
  );
}
