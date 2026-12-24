import type { ReactNode } from "react";
import { StaffMenu } from "@/components/admin/StaffMenu";

// The staff console's frame (ST-097 slice 6): its menu beside each page. Every page keeps its own
// `<main>`; the cards come from the pages' shape (globals.css).
export default function AdminLayout({ children }: { children: ReactNode }) {
  return (
    <div className="staff">
      <StaffMenu />
      {children}
    </div>
  );
}
