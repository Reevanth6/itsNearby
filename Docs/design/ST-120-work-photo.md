# ST-120 A photo from someone who has no shop: design

Status: 2026-12-29, built. The owner decided that it is built (DEC-106 item 2), and on 2026-12-30 that anyone without a shop may send
one, and that a first shop added after the approval needs no photo (DEC-108 items 1 and 5).
Requirements: PROV-02.2, PROV-02.3, API-40.19, API-40.20, API-40.21, 03 §3.2 (`claim_evidence.evidence_type`), SCR-MP-03,
SCR-WC-13, LOC-05 (a home address stays private), S-8 of ST-052 (a photo's location is a signal, never proof).
Security review: `Docs/security/reviews/ST-120.md`.

## 1. What is missing

Every claim needs one document and one photo of the shop front. An electrician, a plumber or a tailor who works from home, or goes to
the customer, has no shop front. They can't send the claim in, or they send a photo of their house, which nobody asked for and which
shows where they live.

## 2. The rule

- A new kind of evidence, `WORK_PHOTO`: a photo of the person's tools, or of them at work. It counts where the storefront photo
  counts (the group `PRESENCE`). The document is still needed.
- **Choosing it is how the claimant says that they have no shop.** Most new businesses have no address yet when they are claimed, so
  there is little to check that against, and no extra question is asked.
- **It isn't taken for a business that has a shop on record:** a branch customers can visit (`STOREFRONT` or `HYBRID`), drafts
  included, archived ones not. Otherwise a photo of any toolbox would do to claim someone else's shop, where today a photo of that
  shop is needed. The claim says which kinds it takes (`requiredEvidence`), so web and Android need no rule of their own.
- **Nor for a VERIFIED business,** shop or not. No claim can win there any more (D038), and a rival whose old claim can still be read
  would otherwise learn from it when the owner prepares a shop.

| Where | What is checked |
|---|---|
| Read (API-40.21) | `requiredEvidence` holds `WORK_PHOTO` only for a business without a shop, not verified |
| Attach (API-40.19) | the same, else `422 invalid_state_transition`: the claim changed since it was read, so web and Android read it again, and a kind no longer taken is no longer chosen. JPG or PNG only, else `422 evidence_not_ready`, as for the storefront photo |
| Submit (API-40.20) | the same again, so a shop added since the attach counts (`422 evidence_required`) |
| The case (API-90.2) | the signal `SHOP_WITHOUT_PHOTO`: there is a shop, and no storefront photo among the evidence |

The check at the attach is an early answer, not the guard: a first branch made at that very moment can let a work photo in. The submission
asks again. A branch and a submission take different locks, so one made at the moment of the submission is caught by the signal only.

**A shop can come after the submission.** Whoever made a draft can add its first branch while staff decide, and staff can link the claim
to a listing that has a shop. The submission's check can't see either, so the case tells whoever decides: "Customers can visit this
business, but no photo of its front was sent". They can ask for the photo, and the reply then takes a storefront photo only. It is a
signal and not a bar: the staff member may know the shop by other means. The business's page in the console shows each branch's kind.

A linked claim keeps its work photo. Its queue is worked out again: HIGH_RISK, CONFLICT, or STANDARD where the claimant created the
listing it was linked to.

## 3. What happens to the photo

- **Who sees it:** staff who review claims, as with every evidence file: opened one by one, logged, limited per hour. Never public.
- **Its location:** Android removes it before the upload, as from a document; only a storefront photo keeps it, as only that is
  compared with a shop. On the web the scan removes it, as from every photo, and keeps no point. If a scan never finishes, a copy with
  its location stays: an older fault that every photo has, BUG-078.
- **No distance is shown:** the evidence row gets no geotag band, as "within 100 m" would say something about a home. The file's own
  row in Media keeps what the scan measured for every photo (`NO_GPS`, `NO_STOREFRONT`); nothing reads it for a work photo.
- **How long:** as the other files of a claim (OD-11, DEC-099, DEC-100). The person's data file names it by its kind.
- **Other people and homes:** the form asks to leave out both, the claimant's home and a customer's (§4). Staff can reject the file and
  ask for another, as today.

## 4. Words

English; it stands in for Kannada until ST-106, as in ST-119.

| Where | Words |
|---|---|
| The kind, web and Android | Photo of your tools, or of you at work (only if you have no shop) |
| Under it, once chosen | JPG or PNG, up to 10 MB. Leave out other people, and anything that shows where you or a customer lives. |
| What a draft claim needs | Add one document from the list and one photo of your shop front. If you have no shop, for example because you work from home or go to your customers, add a photo of your tools or of you at work instead. You can add up to 5 files. |
| Still needed | Add a photo of your shop front. If you have no shop, add one of your tools or of you at work. |
| Still needed, when the work photo no longer counts | A photo of your tools or of you at work isn't enough for a business that customers can visit. Add a photo of its front, from the street. |
| Beside the upload, on what becomes of a file (one sentence of it) | If a photo of your shop front has a location, we check it against your shop's location. We remove the location from every photo. |
| "For businesses", step 3 | Upload one document and one photo of your shop front. If you have no shop, for example because you work from home or go to your customers, send a photo of your tools or of you at work instead. We usually check them within 3 working days. |
| Staff console, the kind | Work photo (the claimant said they have no shop) |
| Staff console, the signal | Customers can visit this business, but no photo of its front was sent |
| Staff console, a branch's kind on the business's page | shop / no shop, service at the customer's place / shop, and service at the customer's place |

A claim on a business with a shop keeps the words it had.

## 5. Database and roll-out

Migration 0087 widens the check on `provider.claim_evidence.evidence_type` (expand only; 0086 is ST-121's). It runs before the new
API. While old and new API run side by side, an old one refuses the new kind when it is attached or submitted, and the person can
try again; reading works in both, as the kind is passed through. An older page shows a kind it doesn't know by its code.

## 6. Not in this change

- **After the approval an owner can add a first shop without a photo of it.** Until now every approved claim had come with a photo of a
  shop front. Accepted for the launch (DEC-108 item 5, the owner's word of 2026-12-30): a verified owner can add another branch without a
  photo today as well, and customers can report a wrong address.
- "It has no shop location", said to a verified person who has no shop: BUG-079.
- What the utility bill's label calls "the shop's address" (OD-09).

## 7. Tests

- **Unit:** the groups with and without a shop; the file types.
- **Integration** (`WorkPhotoTests`): attach, submit and read for a new business, for a draft that already has a shop, for a listing with
  a shop, for one that serves an area only and for one whose shop is archived; a shop added between attach and submit, and after the
  submission (the signal); a linked claim; a reply and an appeal; a verified business, whose old claims answer the same whatever the
  owner prepares; no distance; the database takes the new kind and still refuses an unknown one.
- **Web and Android:** the kind is offered when the API names it, photos only, the line under it, the words with and without it, the
  reason when it no longer counts, a choice that is dropped once the claim takes it no more. The console's words.
- **Walkthrough:** in W-02 a claimant who works from home sends one, and W-03 shows it to staff.
