# Runbook: a locked person asks for their data, or to be deleted

A locked person can't sign in, so they can't export or delete for themself (ST-081 design §5). The law still gives them both
(DPDP). They ask through the grievance form, which needs no sign-in.

**Owner of this procedure:** the Grievance Officer, who is the product owner (DEC-078). **Time limit:** the grievance form's
own: acknowledged within 24 hours, answered within 15 days.

1. **Is it them?** Reply in the grievance ticket and ask for proof that they hold the account's number. Never write the number in
   the ticket, and never send data to a contact that isn't the account's.
2. **Should the lock stay?** A second admin reads the reason on the person's page (`/v1/admin/users/{id}`, `lock`).
3. **If the lock was a mistake:** unlock. They export or delete in the app themself. Done.
4. **If it must stay:** deletion requests made before the lock go on by themselves. For a new one, or for an export, there is
   **no command yet**: tell the developer, who adds one before it is answered. Don't unlock the account for it and don't edit
   the database by hand.
5. Write what was done in the ticket, without personal data.
