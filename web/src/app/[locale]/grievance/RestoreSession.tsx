"use client";

import { useEffect } from "react";
import { restoreSession } from "@/lib/auth";

/** Restores a signed-in session, so the form knows the account is a way to reply (design §3). */
export function RestoreSession() {
  useEffect(() => {
    void restoreSession();
  }, []);
  return null;
}
