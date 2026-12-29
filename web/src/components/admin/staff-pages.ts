// The staff console's pages, once for its menu and its home (ST-097 slice 6). Only what is built:
// the API decides who may use each (OPS-01, ARC-07.3).
export const STAFF_PAGES = [
  { href: "/admin/verification", menu: "Claims", title: "Verification queue (claims)" },
  {
    href: "/admin/branches",
    menu: "Branches",
    title: "Branches to check (shop locations and phone changes)",
  },
  {
    href: "/admin/business-renames",
    menu: "Names",
    title: "Names to check (new names of verified businesses)",
  },
  {
    href: "/admin/business-websites",
    menu: "Websites",
    title: "Websites to check (links that businesses want customers to see)",
  },
  {
    href: "/admin/reports",
    menu: "Reports",
    title: "Reports of wrong information and possible fraud",
  },
  { href: "/admin/grievances", menu: "Grievances", title: "Grievances" },
  { href: "/admin/businesses", menu: "Businesses", title: "Find a business (and suspend it)" },
  {
    href: "/admin/users",
    menu: "People",
    title: "Find a person (and lock the account): Platform Admins only",
  },
  { href: "/admin/zero-results", menu: "Searches", title: "Searches that found nothing" },
] as const;
