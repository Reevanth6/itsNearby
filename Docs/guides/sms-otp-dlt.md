# SMS OTP in India: DLT registration and SMS provider setup (first-time guide)

Written for: the itsNearby owner, doing this for the first time.
Status: preparation guide (2026-11-28; costs checked 2026-12-06, see §6). **Fees, portal screens and timelines change often.** Confirm them on the operator portal before you pay or submit.

## 1. What DLT is and why you need it

- India's telecom regulator TRAI requires **every business SMS** (called A2P: application-to-person) to be registered on a **DLT** (Distributed Ledger Technology) platform run by the telecom operators.
- If it isn't registered, Jio, Airtel, Vi and BSNL **block** the message.
- The OTPs itsNearby sends for sign-in are business SMS, so you need DLT before real users can sign in by SMS.

Four things get registered:

| Item | What it is | itsNearby example |
|---|---|---|
| **Principal Entity (PE)** | Your business, as the sender | Your company → you get a **PE ID** (≈ 19 digits) |
| **Header (Sender ID)** | The 6-letter name shown as the sender | `ITSNBY` → the phone shows e.g. `JM-ITSNBY-S` |
| **Content template** | The exact message text, with variables | "{#var#} is your itsNearby sign-in code…" → a **Template ID** |
| **Telemarketer chain** | The SMS provider(s) allowed to send for you | Your SMS provider's DLT entity |

Since **May 2025** the operators add a suffix to the header: `-S` service, `-T` transactional, `-P` promotional, `-G` government. You don't add it yourself.

## 2. Before you start (prerequisites)

| # | What | Notes |
|---|---|---|
| 1 | **A registered business** | Private Limited, LLP, partnership or proprietorship. DLT is for businesses, not individuals |
| 2 | **Business PAN** | The name on the PAN must **exactly** match the name you type in the DLT form |
| 3 | **Proof of registration** | GST certificate (preferred), Certificate of Incorporation, Udyam/MSME or Shop & Establishment |
| 4 | **Authorised person** | Their ID proof (Aadhaar/PAN) plus a **Letter of Authorisation** on company letterhead. Most portals provide a format |
| 5 | **Business email and phone** | Portal sign-in and OTP verification. An email on your own domain looks more credible |
| 6 | **Domain/website** (recommended) | Buy `itsnearby.in` / `.com` first. It supports the brand behind the header and is needed if you ever put links in an SMS |
| 7 | **Brand proof for the header** (sometimes asked) | Trademark application, website or GST trade name showing "itsNearby" |

## 3. Choose an SMS provider first

You need an SMS provider (the operators call them "telemarketers", TM). You register your PE on DLT yourself, then link the provider.

| Check | Why it matters for us |
|---|---|
| OTP-specific API with delivery reports | We measure OTP success ≥ 95 % (ADR-07, devops alerts) |
| Helps with DLT: header/template guidance and chain binding | Saves days the first time |
| WhatsApp OTP on the same account (optional) | Cheaper fallback channel (OD-05 channel order) |
| Price per OTP SMS, with no minimum lock-in | OTP is our largest messaging cost (ADR-07, ADR-10) |
| Indian data residency and support hours | DPDP and incident response |

Well-known providers include **MSG91**, **Gupshup**, **Kaleyra** and **Route Mobile**. Ask two of them for a quote on OTP SMS per message at 10k, 1 lakh and 10 lakh SMS/month. The app talks to the provider through the `IOtpSender` adapter, so switching providers later is a configuration change, not a rewrite.

## 4. Step-by-step

### Step 1: Register as a Principal Entity on **one** operator portal (≈ 1–3 working days)

- Pick any **one** portal. The registration is shared with all operators, so you don't repeat it:
  - Jio TrueConnect (`trueconnect.jio.com`)
  - Airtel DLT (`dltconnect.airtel.in`)
  - Vi Vilpower (`vilpower.in`)
  - BSNL, or Tata (Smartping)
- Sign up, verify by OTP, then choose **Enterprise / Principal Entity**.
- Fill in the entity details exactly as on the PAN, choose the business category (e.g. "IT / Internet services") and upload: PAN, GST or registration certificate, Letter of Authorisation, and the authorised person's ID.
- Pay the registration fee: about ₹5,900 (₹5,000 + GST) on Jio and Airtel in 2026 sources; "free" claims come from older pages (§6). **Check on the portal.**
- After approval you get your **PE ID**. Save it.

### Step 2: Register the header (Sender ID) (≈ 1–3 working days)

- Header type: **Transactional/Service** (not promotional), which is the right type for OTP.
- 6 letters only, related to your brand. Suggestions in order: `ITSNBY`, `NEARBY`, `ITSNRB`. Have 2–3 ready in case one is taken or rejected.
- Upload brand proof if asked.

### Step 3: Register the OTP content template (≈ hours to 3 days)

- Category: **Service Implicit** (OTP / sign-in). Type: text.
- Use `{#var#}` for every variable. The brand name must appear. **No links and no phone numbers** (those would need whitelisting).
- Template to submit (English). Register a Kannada version as a separate template:

```
{#var#} is your itsNearby sign-in code. It expires in 5 minutes. Do not share it with anyone. - itsNearby {#var#}
```

- The first `{#var#}` is the 6-digit code. The last `{#var#}` is the Android app's 11-character auto-read hash. Keep it even before launch, so you don't have to re-register the template later.
- After approval you get a **Template ID**. Save it.

### Step 4: Bind your SMS provider (PE–TM chain) (same day)

- On the portal, declare your SMS provider (and any intermediary they name) as your **telemarketer chain**. Your provider tells you the exact entity names or IDs to add.
- Since **1 December 2024**, operators **reject** messages whose chain isn't declared or doesn't match. This step is the most common reason first-time OTPs fail.

### Step 5: Whitelisting (only if needed)

- Since October 2024, any **URL, APK link or call-back number** inside an SMS must be whitelisted on DLT. Our OTP template has none, so nothing to whitelist now.
- If a future SMS template contains a link (e.g. `https://itsnearby.in/...`), whitelist the domain first.

### Step 6: Connect the provider and test

- In the provider's dashboard, enter the PE ID, header and Template ID. Create an API key.
- **Do not put the key in the repo.** It goes in the GitHub/DigitalOcean secret store. I'll wire it to `Otp:Sms:*` settings in the `IOtpSender` adapter (`.env.example` lists the keys only).
- Test on **one number each** on Jio, Airtel, Vi and BSNL: delivered in under 10 s, correct sender, and auto-read works on Android.

### Step 7: Optional: WhatsApp OTP as a cheaper channel or fallback (≈ 1–2 weeks)

- Needs **Meta Business verification** of your company, a phone number dedicated to the WhatsApp Business API, and an approved **authentication template**, usually set up through the same provider.
- Our channel rules (ADR-07, OD-05) allow the user to choose WhatsApp or SMS for OTP.

## 5. Timeline and checklist

| Week | Task | Done |
|---|---|---|
| 0 | Company registered; PAN/GST ready; domain bought | ☐ |
| 0 | Get quotes from 2 SMS providers; pick one | ☐ |
| 1 | PE registration submitted → PE ID | ☐ |
| 1 | Header submitted → approved | ☐ |
| 1–2 | OTP templates (EN + KN) → Template IDs | ☐ |
| 2 | Telemarketer chain bound | ☐ |
| 2 | Provider configured; tests pass on 4 operators | ☐ |
| 2–3 | (Optional) WhatsApp Business verification and template | ☐ |

When done, send me the **PE ID, header and Template IDs**, never the API key itself. Put the API key in the secret store yourself. I'll enable the real adapter in staging first.

## 6. What it costs (checked 2026-12-06)

These prices come from 2026 provider and blog pages, not from operator rate cards, and some of those pages are written by competing providers. Confirm on the portal and with the provider before you pay. GST (18 %) is extra unless a row says otherwise.

### Fixed costs

| Item | Cost | Notes |
|---|---|---|
| Principal Entity registration | **₹5,900** (₹5,000 + GST) on Jio and Airtel | Most sources say one-time; some say yearly, so ask the portal. Vi figures conflict (₹5,000 or ₹5,900). "Free" claims come from older, undated pages |
| Header and templates | Free | After the entity is approved |
| Registered business and domain | Already needed (§2) | Not a DLT fee |

### Per-message costs

| Provider | Rate at low volume | Smallest purchase |
|---|---|---|
| MSG91 | ≈ ₹0.25 an SMS at the 5,000 tier, down to ≈ ₹0.16 at ≈ 9.6 lakh | Its first published tier is 5,000 SMS (≈ ₹1,250 + GST); one comparison says there is no minimum, so ask |
| 2Factor | ≈ ₹0.165–0.18 per **delivered** OTP (undelivered ones are refunded) | Not found |
| Fast2SMS | ₹0.25 an SMS on a ₹100 recharge, down to ₹0.11 at ₹6 lakh | ₹100 |

### Example: 100 OTP SMS a month

At ≈ ₹0.25 + GST, 100 SMS cost about ₹30 a month, or ₹354 a year.

| Setup | First year | Later years |
|---|---|---|
| Own DLT, provider topped up ₹100 at a time | ≈ ₹6,250 (₹5,900 + ₹354) | ≈ ₹354, plus ₹5,900 if the operator charges yearly |
| Own DLT, provider sells a 5,000-SMS pack | ≈ ₹7,400 (₹5,900 + ≈ ₹1,475; the pack lasts about 4 years) | ₹0 until the pack runs out, plus ₹5,900 if the operator charges yearly |
| Provider's shared route, no DLT of your own | ≈ ₹354 | ≈ ₹354 |

At this volume the registration fee is about 95 % of the first year's cost, about ₹5 an OTP. It is a fixed cost, so it matters less as volume grows.

### Options while volume is small

- **The provider's shared OTP route.** The provider sends your code under its own DLT registration, with its sender name and a fixed, generic template. No registration fee; ₹100 to start. Limits:
  - The sender is not itsNearby.
  - The text can't carry our brand or the Android auto-read hash (Step 3). Fast2SMS also caps the variable at 30 characters.
  - It needs the real SMS adapter behind `IOtpSender`, which isn't built yet (an ST-010 follow-up).
  - Fine for a pilot or staging with real phones; not for the public launch.
- **Firebase phone auth.** About $0.06–0.07 an SMS in India; Google's pricing page says the first 10 SMS a day aren't billed, so 100 a month would likely cost nothing. But it replaces our own OTP sign-in (ST-010, ADR-07) and costs 20–25 times a domestic provider at scale. Not recommended.
- **WhatsApp OTP (Step 7).** Needs no DLT, but needs Meta business verification. Its price was not checked here.
- **Avoid "no-DLT" international routes** (for example Fast2SMS Quick SMS, ≈ ₹5–7 an SMS from a random number). They cost 20 times more and work around TRAI's rules.

### Recommendation

1. **Now:** pay nothing. The fake sender covers development and CI (§7).
2. **Pilot with real phones:** a provider's shared OTP route with a ₹100 top-up, once the real SMS adapter exists.
3. **Before the public launch:** register your own DLT (≈ ₹5,900). Launch tracker C6 needs the DLT templates, and only your own header and template give the branded sender and Android auto-read.

## 7. Until then

Development and testing use the **fake OTP sender**: codes are shown in the developer log, and only in Development. It can never run in Production; the API refuses to start (ARC-06.3). Nothing in the build waits for DLT. Only the public launch does (launch-readiness D-items).

## Sources

- [DLT registration step-by-step: Entity ID, header, template and API wiring (SMS Gateway Center)](https://www.smsgatewaycenter.com/blog/dlt-registration-step-by-step-guide-india/)
- [DLT registration guide for businesses (Corefactors)](https://www.corefactors.ai/blogs/dlt-registration-guide-india)
- [DLT registration: process, fees and time (Ojiva)](https://www.ojiva.ai/blogs/dlt-registration-bulk-sms-india/)
- [Ultimate guide to DLT registration in India 2026 (Codebuzzers)](https://www.codebuzzers.com/ultimate-guide-to-dlt-registration-in-india-2026-process-portals-and-documents/)
- [TRAI header suffix mandate (Tanla)](https://www.tanla.com/udayreddy/trai-mandates-new-message-suffixes-heres-what-you-need-to-know)
- [TRAI's new SMS format explained (Storyboard18)](https://www.storyboard18.com/how-it-works/why-your-sms-now-looks-like-a-code-trais-new-message-format-explained-70270.htm)
- [TRAI press release on URL whitelisting and chain enforcement (PR 92 of 2024)](https://cms.trai.gov.in/sites/default/files/2024-12/PR_No.92of2024.pdf)
- [OTP blocking deadline extension (Digit)](https://www.digit.in/news/telecom/jio-airtel-and-vodafone-idea-will-not-block-otps-from-nov-1-as-trai-extends-deadline.html)
- [How to whitelist URLs and numbers in the DLT portal (Zoho)](https://help.zoho.com/portal/en/kb/campaigns/user-guide/sms-campaigns/articles/how-to-whitelist-urls-and-phone-numbers-in-the-dlt-portal-24-9-2024)
- [MSG91 DLT template scrubbing rules](https://msg91.com/help/MSG91/dlt-template-scrubbing-filtering-rules)

Costs (§6), checked 2026-12-06:

- [DLT registration: fees, portals, steps (2026) (compoundlab)](https://compoundlab.in/blog/dlt-registration)
- [DLT registration charges in India (nexcomm)](https://nexcomm.in/blog/dlt-registration-charges)
- [DLT registration for SMS in India: the complete 2026 guide (QuickAuth)](https://quickauth.in/blog/dlt-registration-guide-india)
- [Jio DLT registration (SMSCountry)](https://www.smscountry.com/blog/jio-dlt-registration-guide/)
- [MSG91 pricing 2026 compared with UDO](https://uniquedigitaloutreach.in/msg91-vs-udo-sms-pricing-full-cost-comparison/)
- [SMS OTP pricing in India 2026 (Message Central)](https://www.messagecentral.com/en-in/blog/sms-otp-pricing-india)
- [Best OTP service providers in 2026 (Authgear)](https://www.authgear.com/post/best-otp-service-providers/)
- [Best OTP SMS providers in India 2026 (messagebot)](https://messagebot.in/blog/best-otp-sms-providers-in-india/)
- [Fast2SMS OTP SMS API](https://www.fast2sms.com/otp-sms)
- [Fast2SMS: OTP SMS via API without DLT registration](https://www.fast2sms.com/OTP-SMS-via-API-without-DLT-Registration)
- [Fast2SMS Quick SMS without DLT](https://www.fast2sms.com/quick-sms-without-dlt)
- [OTP providers without DLT in India (StartMessaging)](https://startmessaging.com/blog/otp-providers-without-dlt-india)
- [Google Identity Platform pricing](https://cloud.google.com/identity-platform/pricing)
- [Firebase Authentication pricing explained (Logto)](https://blog.logto.io/firebase-authentication-pricing)
