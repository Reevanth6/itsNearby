# BUG-054: the owner's pages in each business's own words

Status: APPROVED by the owner, 2026-12-30: "Yes to all" (DEC-112). English only while Kannada is on hold (DEC-071).

## Which words a business gets

- **The list and the Today page** go by what the business does, as the QR standee does (DEC-083 item 7, DEC-085): everything it
  does is a service, everything is a rental, or everything is a PG, hostel, co-living or service apartment. Any other business
  keeps today's "Products and services".
- **The add and edit forms** go by the category chosen in the form.
- **The branch page** goes by what customers see of the address: the shop's address, or only an area. A PG has a few words of its
  own there, by its first category, as today.
- A shop's words change only in table 3.

## 1. The list, its links and the Today page

| Where | Now | Services only | Rentals only | PG or service apartment |
|---|---|---|---|---|
| Heading and link | Products and services | Services | Items for rent | Rooms |
| Button | Add a product or service | Add a service | Add an item for rent | Add a room type |
| Button, first time | Add your first product or service | Add your first service | Add your first item for rent | Add your first room type |
| Empty list | No products or services here yet. | No services here yet. | No items for rent here yet. | No rooms here yet. |
| Today page's link | See all products and services | See all services | See all items for rent | See all rooms |
| Catalog editor's link | Manage this branch's products and services | Manage this branch's services | Manage this branch's items for rent | Manage this branch's rooms |
| Tag on each row | Service | Service | For rent | Room |
| Third column | Stock or service details | Service details | Availability and details | Availability and details |
| Line in that column | Service details | Service details | Rental details | Room details |
| Availability not said yet | Tell customers whether they can rent it now. | (none) | Tell customers whether they can rent it now. | Tell customers whether you have a place free in it now. |
| Search box | Search by name, brand, model or SKU | Search by name or your own code | Search by name, brand, model or your own code | Search by name or your own code |

The refusals on these pages ("Until your business is verified, you can't add products or services.") take the same nouns: services,
items for rent, rooms. The two that speak of "their prices and stock" say "their prices and details".

## 2. The add and edit forms

| Where | Now | Service | Item for rent |
|---|---|---|---|
| Title | Add a product or service | Add a service | Add an item for rent |
| Name's example | e.g. Usha ceiling fan 1200 mm | e.g. Kitchen tap repair | e.g. Honda Activa 6G scooter |
| Brand and model | What makes it this service. The name, brand, model and these details decide which product it is. | The two boxes go. One saved before can still be corrected. | Brand and model. If you give both, list each model once, not every one you have. |
| Own code | SKU – your own code (optional) | Your own code (optional) | Your own code (optional) |
| Own code's hint | … the people who manage this branch's products do. | … the people who manage this branch do. | … the people who manage this branch do. |
| Same thing twice | This branch already lists this, with the same name, brand, model and details. | This branch already lists a service with this name. Give this one another name. | This branch already lists this item. Change its name, brand or model. |
| Same code twice | Another product or service at this branch has this SKU. | Something else at this branch already has this code. | Something else at this branch already has this code. |
| Edit: brand and model | … decide which service it is. Changing any of them lists it as a different service. | (as now, only where one was saved) | The brand and model decide which item it is. Changing either lists it as a different item. |

A room type keeps its form (DEC-091); its own code and "same code twice" change as above.

## 3. The branch page: one sentence that is true of every business

| Now | New |
|---|---|
| Shop number, building and street | Shop or door number, building and street |
| Enter the shop number, building and street. | Enter the shop or door number, building and street. |
| I'm at my shop now – use my location | I'm at this branch now – use my location |
| Use this only when you're at your shop. | Use this only when you're there. |
| Move closer to your shop entrance and try again. | Move closer to the entrance and try again. |
| Confirm your shop location | Confirm this branch's location |
| … until you confirm it by GPS at the shop. | … until you confirm it by GPS at the branch. |
| Confirm it by GPS when you're at the shop. | Confirm it by GPS when you're at the branch. |
| We could find only the locality, not your shop. Use your location when you're at the shop. | We could find only the locality, not the exact place. Use your location when you're at the branch. |
| … or use your location at the shop. | … or use your location at the branch. |
| If you're at your shop, use your location instead. | If you're at the branch, use your location instead. |
| Set your shop's location. | Set this branch's location. |
| {branch}: confirm your shop location. Tap once when you're at the shop, so distances are exact (web and Android) | {branch}: confirm its location. Tap once when you're there, so distances are exact |

## 4. A branch that shows only its area: home visits, and a PG that keeps its address back

| Now | New |
|---|---|
| Add opening hours so customers know when to come. You can publish without them. | Add opening hours so customers know when to call. You can publish without them. |
| Print a page for your counter or wall. Customers scan it to see your prices and hours. | Print a page to show or hand out. Customers scan it to see your prices and hours. |
| A5, for the counter | A5, small |
| A4, for the wall | A4, large |

A PG that keeps its address back isn't told to put the page at its gate: that would tie the listing to the address.

## 5. A PG's branch page

| Now | New |
|---|---|
| Type | What customers see of your address |
| Shop – customers visit | The address, with directions |
| Service at the customer's place | Only the area |
| This can't be changed. For another type, add a new branch. | This can't be changed. For the other choice, add a new branch. |
| We use it only to check where you work. Customers see the areas you serve, not this address. | We use it only to check the place. Customers see your area, not this address, and call you for it. (DEC-091's words) |
| Set the areas you serve. | Choose where people find you. |
| Customers never see your address: only the areas you serve. | Customers never see your address: only your area. |
| Serves: {locality} (in "What customers will see") | In {locality}. Call for the address. (what the public page says already) |

## The three questions, and the owner's answers

1. Are these words right? **Yes.**
2. May the Brand and Model boxes leave the service form, as they did for rooms? **Yes.**
3. May a PG's QR page print "Scan for rooms and rent" in place of "Scan for rental prices"? **Yes.**

## Words that the build needed and this list didn't have

They follow the lists above, and were named to the owner with the pull request.

| Where | Words |
|---|---|
| The list of branches, a PG's column "Type" | Customers see |
| The edit page's title in the browser's tab | Edit a service / Edit an item for rent / Edit a room type |
| An item for rent whose brand or model was changed | You changed its brand or model. Saving lists it as a different item. |
| A room with a brand saved before | Brand and model. The brand and model decide which room it is. Changing either lists it as a different room. |
| Another one has the same brand and model | Another service (item, room) at this branch already has this brand and model. Change one of them, or edit that one from your list. |
| Opened after it was deleted | This service (item, room type) wasn't found. It may have been deleted. |
