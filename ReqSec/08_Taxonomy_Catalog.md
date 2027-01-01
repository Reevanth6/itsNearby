# 08 — Taxonomy Catalog: Businesses, Products and Services

Status: **Approved by product owner on 2026-11-27.** Decisions are recorded in §4 and §5. Categories marked ⚠️ follow the category rules in §5.
Refines: OD-03 (launch taxonomy), D025 (broad categories), PROV-07 (proposals), `03 §3.3` (taxonomy schema).

## 1. Principles (approved 2026-11-27)

1. **Open-ended, not fixed.** The taxonomy is **admin-managed data**, not code. Admins add, rename, merge and deactivate clusters and categories at any time from the admin console (OPS-01). Clusters are a table (`taxonomy.clusters`, migration 0005), no longer a fixed list.
2. **Any lawful local business can list.** If no category fits, the provider picks the nearest one and proposes a new one (PROV-07). Admins approve it, map it to an existing category, or reject it. Search still finds the business by name and keywords in the meantime.
3. **Hierarchy:** cluster → category → sub-category (up to 4 levels deep, `depth 0–4`). A business picks up to 5 categories (01 §4.1).
4. **Bilingual:** every cluster and category has EN + KN names and aliases, including transliterations and common misspellings ("barathnatyam", "reshme seere").
5. **Launch priority ≠ limit.** The original four priority clusters (home services, electrical/hardware, appliance repair, everyday retail) are where **provider acquisition** focuses first (D025). Every cluster below is **open for listing and search from R0**.
6. **Each category carries a behaviour profile** (§2) that drives forms, filters, price display and freshness. A new category inherits its parent's profile, so adding one never needs code.

## 2. Behaviour profile per category (admin-configurable)

| Setting | Values | Example |
|---|---|---|
| `kind` | PRODUCT / SERVICE / MIXED | Silk sarees = PRODUCT; Bharatanatyam = SERVICE |
| Typical location type | STOREFRONT / SERVICE_AREA_ONLY / HYBRID | Plumber = SERVICE_AREA; Saree shop = STOREFRONT; Dance school = HYBRID |
| Allowed price types | FIXED, STARTING_AT, HOURLY, QUOTE, plus an optional **free-text price unit** written by the provider (§4 G-1) | "₹1,500 / month", "₹18 / sq ft", "₹350 / plate" |
| Required credential | none, or a named registration the provider must supply for verification (§5) | Doctors: NMC/KMC/AYUSH reg. no.; Real-estate agents: RERA no.; Home food: FSSAI no.; Spa: trade licence |
| Stock tracked? | yes / no | Products yes; services no |
| Freshness windows | price / stock / service details | Groceries stock 2 d; classes fees 90 d |
| Attributes | per category (`attribute_definitions`) | Saree: fabric, weave, origin, colour, occasion. Class: age group, level, mode, batch timings |
| Review dimensions | per category | Classes: teaching quality, punctuality; Plumber: punctuality, price fairness |
| Restricted? | yes → extra verification or display policy (§5) | Doctors, lawyers, pharmacies |

## 3. Clusters and categories

Legend: **P** product · **S** service · **M** mixed · location **SF** storefront, **SA** service-area, **HY** hybrid · ⚠️ = needs a decision (§5).

### 3.1 Home services (ಗೃಹ ಸೇವೆಗಳು), SA mostly
Plumbing · Electrician · Carpentry · Painting & wall texture · Waterproofing & leakage repair · Pest control · Home deep cleaning · Bathroom/kitchen cleaning · Sofa, carpet & mattress cleaning · Water tank & sump cleaning · Masonry & civil repair · Tiling & flooring · False ceiling & POP · Modular kitchen & interiors · Glass & aluminium work · Welding & fabrication (gates, grills) · Roofing & sheet work · Locksmith & key duplication · Borewell drilling & repair · Motor & pump repair · Gardening & landscaping · Packers & movers · Home sanitisation · CCTV & intercom installation · Inverter/UPS & solar installation · Gas stove & LPG pipeline repair · Chimney & hob cleaning · Curtains, blinds & mosquito-net fitting · Invisible grills & safety nets · Furniture assembly & repair · Handyman (odd jobs)

### 3.2 Appliance & electronics repair (ಉಪಕರಣ ದುರಸ್ತಿ), SA / HY
AC service & repair · Refrigerator · Washing machine · Microwave & oven · TV & home theatre · RO / water purifier · Geyser · Mixer, grinder & wet grinder · Fan & cooler repair · Laptop & computer repair · Mobile phone repair · Printer & photocopier · Inverter & battery service · Sewing machine repair · Watch repair · Camera & gaming console repair · Chimney repair

### 3.3 Electrical, hardware & building materials (ವಿದ್ಯುತ್ ಮತ್ತು ಹಾರ್ಡ್‌ವೇರ್), SF, P
Fans (ceiling, table, exhaust, pedestal) · Lights & LED · Switches, sockets & wiring · Cables & wires · MCB/DB & electrical panels · Power tools & hand tools · Paints & painting supplies · Plumbing materials (pipes, taps, fittings) · Sanitaryware & bath fittings · Tiles & granite · Plywood, laminates & boards · Cement, sand & aggregates · Steel & TMT bars · Glass & mirrors · Locks & door hardware · Batteries & inverters · Solar panels & water heaters · Water tanks · Safety & fire equipment

### 3.4 Groceries & daily needs (ದಿನಸಿ ಮತ್ತು ದೈನಂದಿನ ಅಗತ್ಯಗಳು), SF, P
Kirana / general store · Supermarket · Fruits & vegetables · Milk & dairy · Meat, chicken & fish · Eggs · Bakery · Sweets & snacks · Dry fruits & spices · Organic & millet stores · Drinking water cans · LPG distributor · Pooja items · Flowers & garlands · Personal care & toiletries (e.g. toothbrush, soap) · Household & cleaning supplies · Newspaper & milk delivery agents (SA)

### 3.5 Classes & learning (ತರಗತಿಗಳು ಮತ್ತು ಕಲಿಕೆ), HY / SA (in-person only; no online classes, §4 G-2)
- **Dance:** Bharatanatyam · Kuchipudi · Kathak · Mohiniyattam · Odissi · Folk (Dollu Kunitha, Yakshagana) · Western / hip-hop / contemporary · Bollywood · Salsa & ballroom · Zumba · Kids' dance
- **Music, vocal:** Carnatic · Hindustani · Light / film music · Bhajans & devotional · Western vocal
- **Music, instruments:** Veena · Mridangam · Violin · Flute · Tabla · Sitar · Guitar · Keyboard & piano · Drums · Ukulele · Harmonium · Nadaswaram
- **Art & craft:** Drawing & painting · Sketching · Rangoli · Pottery · Clay modelling · Calligraphy · Craft & DIY · Tanjore / Mysore painting
- **Academic tuition:** Pre-primary · Primary · Middle school · High school (State, CBSE, ICSE, IGCSE/IB) · PU / Class 11–12 (Science, Commerce, Arts) · Subject tutors (Maths, Science, English, Kannada, Hindi) · Home tutors ⚠️ (individuals from R1; tuition centres at R0)
- **Competitive exams:** NEET · JEE · KCET · CA/CS · UPSC/KPSC · Banking & SSC · CAT/GRE/GMAT · IELTS/TOEFL
- **Languages:** Spoken English · Kannada · Hindi · Sanskrit & shlokas · French · German · Japanese · Spanish
- **Technology:** Computer basics · Coding for kids · Programming & data · Robotics & STEM · Tally & accounting software · Graphic design · Digital marketing
- **Mind skills:** Abacus · Vedic maths · Chess · Handwriting · Public speaking · Memory skills
- **Sports coaching:** Cricket · Football · Badminton · Tennis · Table tennis · Swimming · Skating · Basketball · Athletics · Karate · Taekwondo · Kalaripayattu · Boxing · Archery
- **Fitness & wellbeing classes:** Yoga · Meditation · Pilates · Aerobics
- **Life & vocational skills:** Driving school · Cooking & baking · Tailoring & embroidery · Beautician & makeup course · Mehendi · Photography · Theatre & acting · Film-making · Gardening workshops
- **Early childhood:** Pre-school / play school ⚠️ · Activity centres · Summer camps

### 3.6 Clothing & textiles (ಬಟ್ಟೆ ಮತ್ತು ಜವಳಿ), SF, P (tailoring S)
- **Sarees:** **Silk sarees** (Mysore silk, Kanjeevaram/Kanchipuram, Ilkal, Molakalmuru, Banarasi) · Cotton sarees · Designer sarees · Saree draping & pre-pleating (S)
- Menswear · Womenswear · Kidswear · Ethnic wear (kurta, lehenga, dhoti, veshti) · Western wear · Innerwear · Sportswear · School uniforms · Fabrics & dress materials · Handloom & khadi · Footwear · Bags & luggage
- **Services:** Tailoring & stitching · Blouse stitching · Alterations · Embroidery & aari work · Costume & ethnic-wear rental

### 3.7 Food & dining (ಆಹಾರ ಮತ್ತು ಊಟ), SF, M
Restaurants · Darshini & tiffin centres · Military hotels · Cafés · Bakeries & cake shops · Sweet shops · Juice & chaat · Ice cream · Mess / meals · Home-made food & tiffin services ⚠️ · Catering · Cloud kitchens. *Discovery and call only; no ordering (D001).*

### 3.8 Beauty & wellness (ಸೌಂದರ್ಯ ಮತ್ತು ಸ್ವಾಸ್ಥ್ಯ), SF / SA
Salon & barber · Beauty parlour · Bridal makeup · Home salon services (SA) · Mehendi artist · Nail art · Spa & massage ⚠️ · Tattoo & piercing · Gym (also 3.19) · Ayurvedic wellness centres

### 3.9 Health & medical (ಆರೋಗ್ಯ ಮತ್ತು ವೈದ್ಯಕೀಯ), restricted ⚠️
Pharmacy / medical store ⚠️ · Clinics & doctors (GP, dentist, paediatrician, gynaecologist, dermatologist, ENT…) ⚠️ · Hospitals & nursing homes · Diagnostic labs & sample collection · Physiotherapy · Eye clinics & opticians · Ayurveda, homeopathy, siddha, unani ⚠️ · Home nursing & caretakers ⚠️ · Medical equipment sale & rental · Ambulance services · Counselling & mental health ⚠️

### 3.10 Vehicles & automotive (ವಾಹನ ಸೇವೆಗಳು), SF / SA
Car service & repair · Bike service & mechanic · Tyres & puncture repair · Car wash & detailing · Denting & painting · Vehicle batteries · Spare parts & accessories · Towing & roadside help · EV charging & EV service · Self-drive rentals · Driving school (also 3.5) · Pollution (PUC) testing · RTO documentation agents ⚠️

### 3.11 Mobiles, computers & electronics (ಮೊಬೈಲ್ ಮತ್ತು ಎಲೆಕ್ಟ್ರಾನಿಕ್ಸ್), SF, P
Mobile phones & accessories · Laptops & computers · Computer peripherals · TVs & home appliances retail · Cameras · CCTV & security devices · Gaming · Refurbished electronics · Electronics components

### 3.12 Furniture & home décor (ಪೀಠೋಪಕರಣ ಮತ್ತು ಗೃಹಾಲಂಕಾರ), SF, P
Furniture · Mattresses · Home décor · Curtains & upholstery · Kitchenware & utensils · Carpets & rugs · Lighting décor · Furniture & appliance rental

### 3.13 Jewellery, watches & accessories (ಆಭರಣ ಮತ್ತು ಪರಿಕರಗಳು), SF, P
Gold & diamond jewellery · Silver articles · Imitation / fashion jewellery · Jewellery repair & polishing (S) · Watches · Eyewear (also 3.9 opticians) · Bags, belts & wallets

### 3.14 Events, weddings & occasions (ಕಾರ್ಯಕ್ರಮ ಮತ್ತು ಮದುವೆ ಸೇವೆಗಳು), SA / HY
Event planners · Wedding planners · Decorators & flower decoration · Photographers & videographers · Caterers · Function & party halls · Tent, shamiana & chairs · Sound, lights & DJ · Band, nadaswaram & live music · Invitation printing · Cake makers · Return gifts · Makeup artists (also 3.8) · Kids' party entertainers · Magicians & anchors

### 3.15 Religious & cultural services (ಧಾರ್ಮಿಕ ಮತ್ತು ಸಾಂಸ್ಕೃತಿಕ ಸೇವೆಗಳು), SA
Purohit / priest services (pooja, homa, griha pravesha, weddings) · Temple & pooja items (also 3.4) · Astrology & horoscope ⚠️ · Vastu consultants ⚠️ · Funeral & last-rites services ⚠️

### 3.16 Professional & business services (ವೃತ್ತಿಪರ ಸೇವೆಗಳು), restricted in part ⚠️
CA, tax & GST filing · Accountants & bookkeeping · Lawyers & advocates ⚠️ · Notary ⚠️ · Real-estate agents & brokers ⚠️ · Architects · Interior designers · Insurance agents ⚠️ · Documentation agents (passport, PAN, Aadhaar help) ⚠️ · Translation · Digital marketing & web design · IT support & networking · Courier & parcel services · Security services & guards · Manpower agencies

### 3.17 Printing, stationery & books (ಮುದ್ರಣ ಮತ್ತು ಲೇಖನ ಸಾಮಗ್ರಿ), SF
Xerox & printing · DTP & lamination · Flex & banner printing · Visiting cards · Stationery · School & office supplies · Bookstores · Second-hand books · Rubber stamps

### 3.18 Pets & animals (ಸಾಕುಪ್ರಾಣಿಗಳು)
Pet shops & pet food · Veterinary clinics ⚠️ · Pet grooming (SF/SA) · Pet boarding & daycare · Pet training · Aquariums & fish · Pet sale / breeders ⚠️

### 3.19 Sports & fitness (ಕ್ರೀಡೆ ಮತ್ತು ಫಿಟ್‌ನೆಸ್)
Gyms & fitness centres · Sports goods shops · Turf, courts & grounds (booking by phone only, D001) · Swimming pools · Cycling shops & repair · Personal trainers (SA)

### 3.20 Travel, transport & logistics (ಪ್ರಯಾಣ ಮತ್ತು ಸಾರಿಗೆ)
Travel agents & tour operators · Taxi & cab operators · Tempo & goods transport · Bus & train ticket agents · Packers & movers (also 3.1) · Courier (also 3.16) · Bike & car rental (also 3.10)

### 3.21 Childcare, eldercare & domestic help (ಮಕ್ಕಳ, ಹಿರಿಯರ ಆರೈಕೆ ಮತ್ತು ಮನೆಗೆಲಸ), restricted ⚠️
Day care & crèche ⚠️ · Babysitters & nannies ⚠️ · Elder care & attendants ⚠️ · Maids & housekeeping ⚠️ · Cooks ⚠️ · Personal drivers ⚠️. *R0: registered agencies only; individuals from R1 with ID verification (§5 Q6).*

### 3.22 PGs, stays & rentals (ಪಿಜಿ, ವಸತಿ ಮತ್ತು ಬಾಡಿಗೆ)
PG, hostels & co-living ⚠️ · Service apartments & guest houses · Co-working spaces · Storage & warehousing · Event equipment rental

### 3.23 Garden, plants & agriculture (ತೋಟ, ಸಸ್ಯ ಮತ್ತು ಕೃಷಿ)
Plant nurseries · Garden tools & pots · Seeds & fertilisers · Terrace gardening services (SA) · Agricultural equipment & supplies

### 3.24 Toys, hobbies & gifts (ಆಟಿಕೆ, ಹವ್ಯಾಸ ಮತ್ತು ಉಡುಗೊರೆ)
Toy stores · Gift shops · Musical instrument shops · Art & craft supplies · Hobby & collectibles · Party supplies · Handicrafts (Channapatna toys, sandalwood)

### 3.25 Banking & finance (ಬ್ಯಾಂಕಿಂಗ್ ಮತ್ತು ಹಣಕಾಸು), restricted ⚠️
Banks & ATMs ⚠️ · Money exchange ⚠️ · Gold loan ⚠️ · Loan agents ⚠️

### 3.26 Not allowed on the platform (proposed)
Liquor sale · Tobacco & vape · Firearms & weapons · Adult services · Gambling & betting · Unlicensed money-lending · Loan agents · Prescription-drug prices/stock · Individual animal sale · Anything illegal in Karnataka/India. Proposals in these areas are auto-rejected (§5 Q1, approved).

## 4. Catalog gaps: decisions (approved 2026-11-27)

| # | Gap | Decision |
|---|---|---|
| G-1 | Prices are often "per month", "per sq ft", "per plate", "per day". | **Free-text price unit.** On FIXED, STARTING_AT and HOURLY offers the provider may type a unit (optional, 1–20 characters, e.g. "month", "sq ft", "plate", "session"). Display: "₹1,500 / month", "Starting at ₹18 / sq ft". The text is moderated (no phone numbers or URLs) and translated only if the provider enters a KN version. Price filter and sort compare the amount only, and the unit is always shown next to it. QUOTE still has no amount and no unit. |
| G-2 | Online-only classes/consultations. | **No online classes or online-only providers.** itsNearby lists in-person businesses only: a storefront, a service area, or both. There is no ONLINE mode and no "Online" section. Descriptions may mention that a provider also teaches online, but search never returns location-less providers. |
| G-3 | Class batches ("Sat 4–5 pm, age 6–10"). | **Information only.** Optional `batches[]` on class offers (day(s), start–end time, age group, level, free-text note). Shown on the offer; no booking, enrolment or seat count (D001). |
| G-4 | 26 clusters is too many for the home screen. | Home shows **8 admin-chosen shortcut clusters** plus "All categories" (02 SCR-MC-03). |

## 5. Category rules (approved 2026-11-27)

| Q | Category | Rule |
|---|---|---|
| Q1 | Blocked (§3.26): liquor sale, tobacco & vape, firearms & weapons, adult services, gambling & betting, unlicensed money-lending, anything illegal | **Blocked at launch.** No category exists. Taxonomy proposals in these areas are auto-rejected. Listings found by moderation are suspended (RPT-02.3). |
| Q2 | Doctors, clinics, hospitals, AYUSH | Verification **requires a medical registration number** (NMC/KMC/state AYUSH council). Consultation fees only as STARTING_AT. Reviews use service dimensions only (waiting time, staff behaviour, cleanliness); review text making medical-outcome claims is rejected by moderation. |
| Q3 | Pharmacies | Listed as a business with hours and contact. General products (OTC, personal care) may be listed. **No per-medicine stock or prices for prescription drugs.** |
| Q4 | Lawyers, advocates, notary | **Directory entry only:** name, categories, area, hours, phone. No prices, promotions, ratings or reviews, and they are excluded from the coverage-specificity bonus and "Nearby" home highlights. **For the pilot no lawyer or notary can join (DEC-123), and customers don't see the two categories (DEC-122);** the lawyer says how they may be shown. |
| Q5 | Real-estate agents; PGs & hostels | Agents need a **RERA registration number** for verification. PGs/hostels are listed as businesses only, with no individual room or property listings. *(ST-114, DEC-091:)* a PG, hostel or co-living business lists each **kind of room** once, with the rent for one person, the sharing and who can stay. A room for **women only** is taken only in a branch that shows its area and never its address (LOC-05). |
| Q6 | Individual maids, nannies, babysitters, cooks, drivers, elder attendants, home tutors | **Deferred to R1** with ID verification (government ID + phone OTP) and the label "Background not verified by itsNearby". **Agencies** (registered businesses) can list at R0. |
| Q7 | Pre-schools, day care, crèche | Allowed. A licence is optional; if provided and verified, show "Licence verified". |
| Q8 | Spa & massage | **Storefront only**, with a **trade licence** for verification. Stricter moderation: all photos and descriptions are pre-moderated. |
| Q9 | Home-made food & tiffin services | **FSSAI registration/licence number required** for verification. |
| Q10 | Astrology & vastu | Allowed. Descriptions and offers must not make outcome claims ("guaranteed results"); moderation rejects them. |
| Q11 | Banks, ATMs; gold loan; money exchange; loan agents | Banks/ATMs as **plain directory listings** (unclaimed seed data; no prices or promotions). **Loan agents excluded.** Gold loan and money exchange allowed only for RBI-regulated entities, as directory listings. |
| Q12 | Pets | Pet shops, vets, grooming, boarding, training allowed. **Individual breeders and animal sale excluded** at launch. |
| Q13 | RTO / document agents | Allowed with the mandatory label **"Not a government office"**. |
| Q14 | Funeral & last-rites services | Allowed. **No promotions or sponsored placement**; standard listing only. |
| Q15 | Launch provider recruitment | Actively recruit before 1 Jan 2027 in: Home services, Appliance repair, Electrical & hardware, Groceries & daily needs, **Classes & learning**, **Clothing & textiles**. All other clusters are open for listing and search from R0. |

Enforcement is through each category's behaviour profile (§2): `required credential`, `restricted`, allowed price types, review settings, promotions allowed. These are admin-managed and audited (OPS-01).
