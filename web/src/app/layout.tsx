import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: "itsNearby",
  description: "Find products, shops and services near you in Bengaluru.",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body>{children}</body>
    </html>
  );
}
