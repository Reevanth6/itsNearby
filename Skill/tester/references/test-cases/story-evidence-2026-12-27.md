# Evidence for the 18 stories signed off (2026-12-27)

For each acceptance criterion in a story's scope, the test that proves it, as `path::name`, or the real run. Gathered by reading each
test, not its name; a script checked that every name exists and none is skipped, and one test of each story was read again. CI
passed every one of them on exactly this code (main ca82848f). OUT names the story or the decision that has the criterion. How the
session went, and why 20 stories stay: [story-sign-off-2026-12-27.md](story-sign-off-2026-12-27.md).

## ST-020 Categories and localities APIs

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| API-20.6 item shape, roots in order, icon, `hasChildren` | ReqSec/03:1467 | `backend/tests/ItsNearby.IntegrationTests/ApiDatabaseTests.cs::Top_level_categories_are_listed_in_catalog_order_with_icons` | PASS |
| API-20.6 `parentId`, `lang=kn` | ReqSec/03:1467 | `backend/tests/ItsNearby.IntegrationTests/ApiDatabaseTests.cs::Child_categories_are_listed_in_kannada_with_no_icon` | PASS |
| API-20.6 `cluster` gives its roots | DEC-010 §3 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::A_cluster_lists_its_root_categories` | PASS |
| API-20.6 `q`: names, aliases, Kannada, misspelling | DEC-010 §3 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Search_within_categories_finds_names_aliases_and_misspellings`, `backend/tests/ItsNearby.UnitTests/TaxonomySnapshotTests.cs::Search_ranks_exact_then_word_prefix_then_contains_then_misspellings` | PASS |
| At most 20 results | DEC-010 §3 | `backend/tests/ItsNearby.UnitTests/TaxonomySnapshotTests.cs::Search_can_be_narrowed_to_a_cluster_and_is_capped` tests the cap with 1; the 20 itself is a constant (`TaxonomyEndpoints.cs`) no test pins | PASS |
| `parentId` with `cluster` or `q`, or over 60 units: 400 | DEC-010 §3 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Contradictory_or_oversized_category_queries_are_refused`, `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Values_that_do_not_bind_are_validation_problems` | PASS |
| Visible only when it, its ancestors and cluster are active | DEC-010 §3 | `backend/tests/ItsNearby.UnitTests/TaxonomySnapshotTests.cs::Inactive_categories_their_children_and_inactive_clusters_are_hidden` | PASS |
| `GET /v1/category-clusters`, admin order, `isRestricted` | DEC-010 §3 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Clusters_with_categories_are_listed_in_kannada_in_admin_order` | PASS |
| `GET /v1/categories/{id}`: breadcrumb, inherited profile, attributes | DEC-010 §2-3, 08 §1.6 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::A_category_detail_carries_its_breadcrumb_and_inherited_profile`, `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Stored_profiles_attributes_and_descriptions_reach_the_detail`, `backend/tests/ItsNearby.UnitTests/TaxonomySnapshotTests.cs::Each_field_comes_from_the_nearest_category_that_sets_it` | PASS |
| Unknown or hidden id: 404, not cached | DEC-010 §3 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::An_unknown_category_is_404_and_not_cached` | PASS |
| One snapshot, TTL 300 s, `Cache-Control` | DEC-010 §4 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::The_taxonomy_is_served_from_memory_until_the_cache_expires`, `backend/tests/ItsNearby.UnitTests/TaxonomyCacheTests.cs::The_snapshot_is_reused_until_it_expires_then_reloaded` | PASS |
| One reload; others and a failed reload get the last good one | DEC-010 §4, DEC-025 item 2 | `backend/tests/ItsNearby.UnitTests/TaxonomyCacheTests.cs::During_a_reload_other_requests_get_the_last_good_snapshot_without_waiting`, `backend/tests/ItsNearby.UnitTests/TaxonomyCacheTests.cs::A_failed_reload_keeps_serving_the_last_good_snapshot_and_retries_later` | PASS |
| API-20.7 shape, names, aliases, centroid | ReqSec/03:1468 | `backend/tests/ItsNearby.IntegrationTests/ApiDatabaseTests.cs::Localities_match_names_and_aliases` | PASS |
| API-20.7 cache header, 400 over 60 units | DEC-010 §5 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Locality_search_is_cached_publicly_and_refuses_oversized_queries` | PASS |
| Guests may call them (ID-01.1) | ReqSec/01:46 | every test above calls with no token | PASS |
| Catalog, gazetteer, proposals, admin edits, shortcuts | backlog row | ST-023, ST-021, PROV-07, API-90.10 (ST-081), ST-022 | OUT |

## ST-022 Home shortcuts and All categories

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| DEC-011 §3, 08 G-4: 8 shortcuts in rank order | 08:132 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Home_shortcuts_are_the_ranked_clusters_in_rank_order` | PASS |
| Rank 1-8, unique, admin data; no empty shortcut | DEC-011 §3 | `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::Home_shortcut_ranks_are_checked_by_the_database`, `backend/tests/ItsNearby.IntegrationTests/TaxonomyApiTests.cs::A_ranked_cluster_without_categories_is_not_a_home_shortcut` | PASS |
| SCR-MC-03 grid, then "All categories", 48 dp | ReqSec/02:351 | `mobile/test/features/customer_home_screen_test.dart::home shows the search box first, then the shortcuts and All categories last`, `mobile/test/features/customer_home_screen_test.dart::All categories opens the All-categories screen` | PASS |
| SCR-MC-03 loading, error, retry | ReqSec/02:353 | `mobile/test/features/customer_home_screen_test.dart::shows a spinner while the shortcuts load`, `mobile/test/features/customer_home_screen_test.dart::"Try again" recovers with one tap (WCAG 2.1 AA 2.5.1)` | PASS |
| SCR-WC-01 home on the web, links are anchors | ReqSec/02:585 | `web/src/app/[locale]/page.test.tsx::shows the search box, then the shortcuts in order and All categories last` | PASS |
| SCR-WC-01 "Bengaluru" in the server's page | ReqSec/02:585 | `web/src/components/location/LocationChip.test.tsx::says Bengaluru and sends no origin, in the server render too (SCR-WC-01)` | PASS |
| SCR-WC-01 geolocation only on the tap | ReqSec/02:585 | `web/e2e/location.spec.ts::current location is asked for only on the tap, then used (LOC-01.1)` | PASS |
| SCR-WC-01 links to `/bengaluru/{category}` | ReqSec/02:585 | replaced by `/{locale}/c/{category}` | OUT (DEC-041, ST-042) |
| SCR-MC-12 clusters, categories, sub-categories | ReqSec/02:451 | `web/src/app/[locale]/categories/page.test.tsx::lists its categories; a parent opens its children, a leaf opens Results`, `mobile/test/features/category_browsing_test.dart::a cluster lists its categories; one with sub-categories opens them (DEC-011)` | PASS |
| SCR-MC-12 search within categories | ReqSec/02:451 | `web/src/app/[locale]/categories/page.test.tsx::searches every cluster with the trimmed query and keeps it in the box`, `mobile/test/features/category_browsing_test.dart::a search from All categories looks in every cluster` | PASS |
| SCR-MC-12 empty ones hidden | ReqSec/02:451 | `backend/tests/ItsNearby.UnitTests/TaxonomySnapshotTests.cs::Only_clusters_with_visible_categories_are_listed_in_admin_order` | PASS (as DEC-010 §3 reads it) |
| DEC-011 §4 a category opens Results with `categoryId` | DEC-011 §4 | `mobile/test/features/results/results_screen_test.dart::a category opens its results with its name, filtered to it (DEC-011)`, `web/src/components/search/SearchResults.test.tsx::a category asks for one first, and searches from the one chosen` | PASS |
| Journey: home to All categories | DEC-011 | `web/e2e/categories.spec.ts::the home offers All categories last, opening the category page` | PASS |
| Recent searches; "Nearby"; saved strip; analytics event | ReqSec/02:351 | ST-033; not built (ENG-01); ST-072; no analytics pipeline | OUT (backlog row's scope) |

## ST-031 Query understanding

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| SRCH-02.1 ನಲ್ಲಿ ರಿಪೇರಿ, nalli repair → Plumbing | 03:1515, TC-U-01 | `backend/tests/ItsNearby.IntegrationTests/SearchApiTests.cs::Tap_repair_in_kannada_or_its_latin_spelling_finds_plumbers`, `backend/tests/ItsNearby.IntegrationTests/QueryInterpreterSeedTests.cs::Tap_repair_in_any_script_is_plumbing` | PASS |
| SRCH-02 normalising, scripts, units (steps 2-4) | 01 §3.2 | `backend/tests/ItsNearby.UnitTests/QueryTextTests.cs::Normalize_makes_a_query_comparable_with_indexed_text`, `backend/tests/ItsNearby.UnitTests/TransliterationTests.cs::SoundKey_makes_spelling_variants_equal` | PASS |
| Fillers, joined and split words (5a, 5b) | 01 §3.2 | `backend/tests/ItsNearby.IntegrationTests/QueryInterpreterSeedTests.cs::Filler_phrases_are_removed_and_never_become_a_place`, `backend/tests/ItsNearby.IntegrationTests/QueryInterpreterSeedTests.cs::Joined_and_split_words_find_the_same_category` | PASS |
| SRCH-03.1 a place in the words is the origin | 03:1516 | `backend/tests/ItsNearby.IntegrationTests/SearchApiTests.cs::A_place_in_the_query_overrides_the_device_location`, `backend/tests/ItsNearby.IntegrationTests/QueryInterpreterSeedTests.cs::A_place_in_the_query_is_the_origin` | PASS |
| SRCH-03.2 under 0.7 only offered, literal words kept | 01:229, DEC-072 (5) | `backend/tests/ItsNearby.IntegrationTests/QueryInterpreterSeedTests.cs::A_misspelt_place_is_offered_never_applied`, `backend/tests/ItsNearby.UnitTests/QueryInterpreterTests.cs::A_category_just_below_the_threshold_is_offered_not_applied` | PASS |
| SRCH-03.3 confidence stored per component | 01:230 | `backend/tests/ItsNearby.IntegrationTests/SearchFilterTests.cs::A_sample_keeps_every_component_understood_with_its_exact_confidence` | PASS |
| Step 8 intent | 01 §3.2 | `backend/tests/ItsNearby.UnitTests/QueryInterpreterTests.cs::The_applied_categories_kinds_decide_the_intent` | PASS, but `PROVIDER_NAME` is never returned (`QueryInterpretation.cs:12`); nothing uses it |
| At most the first 20 words are read | DEC-097 | `backend/tests/ItsNearby.UnitTests/QueryInterpreterTests.cs::Only_the_first_twenty_words_of_a_query_are_read` | PASS |
| SQ-1 a service pro is found by category and coverage | 07:13 | `backend/tests/ItsNearby.IntegrationTests/SearchApiTests.cs::Service_area_providers_show_that_they_cover_the_area_never_a_distance_and_local_ones_first` | PASS |
| SQ-2 straight line; SQ-7 geohash cells | 07:14, 19 | `backend/tests/ItsNearby.IntegrationTests/SearchLocationCellTests.cs::A_ring_finds_the_storefronts_at_its_edge_in_every_direction`, `backend/tests/ItsNearby.IntegrationTests/SearchLocationCellTests.cs::The_api_names_a_rings_cells_as_the_database_does` | PASS |
| SQ-3 ladder 5, 10, 20, 50; SQ-5 stop rule and weights | 07:15, 17 | `backend/tests/ItsNearby.UnitTests/SearchOptionsTests.cs::The_build_defaults_follow_07_and_are_valid`, `backend/tests/ItsNearby.UnitTests/SearchRankingTests.cs::The_score_weighs_the_five_features_by_the_configured_weights` | PASS |
| SQ-4 coverage by localities or by radius, one polygon | 07:16 | `backend/tests/ItsNearby.IntegrationTests/BranchServiceAreaApiTests.cs::A_service_area_providers_radius_is_drawn_around_its_locality_never_its_home` (safer than "a private base"), `backend/tests/ItsNearby.IntegrationTests/BranchServiceAreaApiTests.cs::A_locality_with_a_boundary_covers_it`, `backend/tests/ItsNearby.IntegrationTests/BranchServiceAreaApiTests.cs::A_new_set_replaces_the_old_and_overlaps_count_once` | PASS (ST-051). The form offers distance only, DEC-084 item 2 |
| SQ-6 page-one cache | 07:18 | Not built | OUT (DEC-019 item 2, DEC-025 item 3) |
| SQ-8 no boundary → 422 `locality_boundary_missing` | 07:20 | `backend/tests/ItsNearby.IntegrationTests/BranchServiceAreaApiTests.cs::Localities_must_exist_and_have_a_mapped_boundary` | PASS (ST-051) |
| SQ-9 small area above city-wide, a small bonus | 07:21 | `backend/tests/ItsNearby.UnitTests/SearchRankingTests.cs::A_service_area_covering_the_origin_scores_geo_by_its_coverage_size`, `backend/tests/ItsNearby.UnitTests/SearchOptionsTests.cs::A_covering_service_area_scores_more_geo_the_smaller_its_coverage` | PASS. "A better city-wide pro still wins" has no test of its own: it follows from the numbers (bonus at most 0.02, a verified pro +0.075) |
| 30 mixed queries typed by a Kannada speaker (TC-QU-006) | sweep | not run | OUT (DEC-031, DEC-071 item 4) |

## ST-037 Searches counted by area and catalog name

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| A typed first page understood as a category adds one, by day and locality | DEC-027 item 2 | `backend/tests/ItsNearby.IntegrationTests/SearchedNameSearchTests.cs::Searches_counting_the_same_row_at_once_are_all_counted` (8 searches, +8 for Plumbing in Koramangala) | PASS |
| A brand adds one too | DEC-027 items 2, 4; design §2 | real run 2026-12-27: "havells fan" wrote a BRAND row (Havells) and a CATEGORY row in `search.searched_names` | PASS |
| "Did you mean" and typed words never count | DEC-027 items 2, 4 | `backend/tests/ItsNearby.UnitTests/SearchedNameCounterTests.cs::A_did_you_mean_category_an_empty_or_an_over_long_brand_is_not_counted` | PASS |
| Later page, restored list, untyped browse add nothing | DEC-027 item 2 | `backend/tests/ItsNearby.UnitTests/SearchedNameCounterTests.cs::An_untyped_search_a_later_page_or_a_refined_search_is_not_counted` | PASS |
| A refused or failed search adds nothing; one that found nothing counts | DEC-027 item 2, owner 2026-12-12 | Read in the code only (`SearchEndpoints.cs`, `AnswerAsync` returns before the counts; `NamesOf` ignores the results) | PASS by reading, no test |
| ANA-01.1 no person, device, address, point, text | 01:723 | `backend/tests/ItsNearby.IntegrationTests/SearchedNameSearchTests.cs::A_search_understood_as_a_category_is_counted_once_a_day_per_address_and_nothing_personal` (checks the columns) | PASS |
| An address counts once a day; a new key each day | DEC-027 item 7 | the same test; `backend/tests/ItsNearby.UnitTests/SearchedNameCounterTests.cs::A_new_day_forgets_yesterdays_marks_and_a_search_from_before_midnight_still_counts`, `backend/tests/ItsNearby.UnitTests/SearchedNameCounterTests.cs::An_ipv4_address_written_as_ipv6_is_the_same_address_and_ipv6_counts_by_its_64` | PASS |
| A forwarded address only from a trusted proxy | design §9 item 2 | `backend/tests/ItsNearby.IntegrationTests/AuthAbuseTests.cs::Limits_use_the_client_ip_only_when_a_trusted_proxy_forwards_it` (the same resolved address, through sign-in) | PASS |
| A count that fails leaves the answer alone | DEC-025 item 2 | `backend/tests/ItsNearby.UnitTests/SearchedNameCounterTests.cs::A_failure_to_count_is_logged_and_the_search_stands` | PASS |
| Which area is counted | DEC-020 | `backend/tests/ItsNearby.UnitTests/ZeroResultLogTests.cs::A_place_named_in_the_query_is_the_locality_counted` | PASS |
| Gone after 90 days | ARC-04.8 | `backend/tests/ItsNearby.IntegrationTests/SearchedNameSearchTests.cs::The_worker_purges_counts_older_than_90_indian_days` | PASS |
| ANA-01.2 report: area only from 10 searches over 7 days; the row stays | DEC-026 item 11, S-1 | `backend/tests/ItsNearby.IntegrationTests/ZeroResultReportHidingTests.cs::A_locality_shows_only_for_10_searches_over_7_days_and_hidden_rows_of_a_query_are_added_up`, `backend/tests/ItsNearby.IntegrationTests/ZeroResultReportHidingTests.cs::A_report_for_one_locality_over_fewer_than_7_days_is_refused` | PASS |
| AC-ANA-01 a term of 4 sessions not shown | 01:731 | The staff report shows it without its area | OUT, changed by DEC-026 item 11 |
| "Most searched near you" | DEC-027 items 3, 5, 6 | Not built | OUT (step 2b, R1, future backlog) |

## ST-041 Contact gating

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| API-21.0 guest, no consents, signed out, bad token: no contact value | ReqSec/03:1534 | `backend/tests/ItsNearby.IntegrationTests/ProfileContactTests.cs::A_guest_an_unconsented_user_a_signed_out_session_and_a_bad_token_get_the_guest_variant` | PASS |
| API-21.0 signed in: public contacts, AVAILABLE, Directions | ReqSec/03:1534 | `backend/tests/ItsNearby.IntegrationTests/ProfileContactTests.cs::A_signed_in_caller_sees_the_public_contacts_and_directions_to_a_storefront` | PASS |
| LOC-05 a service area never gets Directions | ADR-12 | `backend/tests/ItsNearby.IntegrationTests/ProfileContactTests.cs::A_service_area_provider_shows_its_contacts_but_never_directions`, `backend/tests/ItsNearby.UnitTests/SearchCardsTests.cs::A_service_area_providers_card_never_offers_directions` | PASS |
| API-21.0 on search cards, guest and signed in | ReqSec/03:1534 | `backend/tests/ItsNearby.IntegrationTests/SearchCardPrivacyTests.cs::A_guests_cards_ask_for_sign_in_and_offer_no_directions`, `backend/tests/ItsNearby.IntegrationTests/SearchCardPrivacyTests.cs::A_signed_in_callers_cards_carry_the_public_primary_phone_and_directions_to_a_storefront`, `backend/tests/ItsNearby.IntegrationTests/SearchCardPrivacyTests.cs::A_cards_fields_are_the_allowlisted_ones` | PASS |
| A guest's search reads no phone | design §4 | `backend/tests/ItsNearby.UnitTests/SearchServiceTests.cs::A_guests_page_reads_no_phones_and_asks_for_sign_in` | PASS |
| A failing or slow check shows no phone | design §4 | `backend/tests/ItsNearby.UnitTests/ContactViewersTests.cs::A_check_that_fails_shows_no_contacts_and_is_logged`, `backend/tests/ItsNearby.UnitTests/ContactViewersTests.cs::A_check_slower_than_its_timeout_shows_no_contacts_and_is_logged` | PASS |
| A hidden branch's phone never appears | security S-1 | `backend/tests/ItsNearby.IntegrationTests/BranchAvailabilityRefreshTests.cs::The_branch_batch_keeps_no_row_of_a_branch_that_is_not_public` | PASS |
| DEC-034 a closed business keeps its contacts; phones counted, not logged | decision log | `backend/tests/ItsNearby.IntegrationTests/ProfileContactTests.cs::A_closed_business_keeps_its_contacts_and_directions`, `backend/tests/ItsNearby.UnitTests/ContactViewersTests.cs::Phones_shown_to_a_viewer_are_counted_without_the_numbers` | PASS |
| API-21.0 no shared cache holds a phone | ReqSec/03:1534 | `no-store` asserted on every answer in `ProfileContactTests`; no page-one cache exists (DEC-025) | PASS |
| API-21.6 202, one row, no user, no phone (ENG-04) | ReqSec/03:1542 | `backend/tests/ItsNearby.IntegrationTests/ContactClickApiTests.cs::A_signed_in_users_call_click_is_stored_with_no_user_id`, `backend/tests/ItsNearby.IntegrationTests/ContactClickApiTests.cs::Each_kind_is_stored_under_its_event_name`, `backend/tests/ItsNearby.IntegrationTests/ContactClickApiTests.cs::Fields_the_api_does_not_know_are_never_stored` | PASS |
| API-21.6 401, 403, 404, 400, 429 | design §5 | `backend/tests/ItsNearby.IntegrationTests/ContactClickApiTests.cs::A_guest_is_asked_to_sign_in_and_an_unconsented_user_to_consent`, `backend/tests/ItsNearby.IntegrationTests/ContactClickApiTests.cs::A_branch_that_is_not_public_and_directions_to_a_service_area_are_not_found`, `backend/tests/ItsNearby.IntegrationTests/ContactClickApiTests.cs::A_bad_field_is_refused_and_nothing_is_stored`, `backend/tests/ItsNearby.IntegrationTests/ContactClickApiTests.cs::Clicks_past_the_users_limit_a_minute_are_refused` | PASS |
| Months kept ahead, dropped after 90 days | design §6 | `backend/tests/ItsNearby.IntegrationTests/EventPartitionMaintenanceTests.cs::Months_ahead_are_attached_once_and_a_second_run_does_nothing`, `backend/tests/ItsNearby.IntegrationTests/EventPartitionMaintenanceTests.cs::Months_that_ended_past_the_retention_are_dropped_and_newer_ones_kept` | PASS |
| ADR-12 a guest's tap signs in, then calls once (web) | ReqSec/06:224, AC-UX-09 | `web/e2e/profile.spec.ts::a guest's Call signs in, comes back and calls once (ADR-12, ENG-04)`; both actions: `web/src/components/profile/ContactActions.pending.test.tsx::runs %s once, counted, and takes it out of the URL, under strict mode`; real run TC-J-009 | PASS (ST-042) |
| ADR-12 the same on Android; leaving does nothing | ReqSec/06:224 | `mobile/test/features/profile/contact_bar_test.dart::signs in, and the dialer opens with the number read after it`, `mobile/test/features/profile/contact_bar_test.dart::signs in for directions, and their maps app opens (ADR-13.3)`, `mobile/test/features/profile/contact_bar_test.dart::who leaves sign-in gets nothing opened`, `mobile/test/features/results/card_contact_buttons_test.dart::signs in from a card, and the dialer opens without the profile` | PASS (ST-043) |
| ADR-12 no phone in the page the server sends, JSON-LD | ReqSec/06:232 | `web/e2e/privacy.spec.ts::${path} sends no point, address or phone to a guest` (the HTML and the payload of 8 pages) | PASS |

## ST-071 "Report wrong info" and its staff queue

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| RPT-01, DEC-093 anyone reports a shop or an item, without signing in | ReqSec/01:638 | `web/e2e/reports.spec.ts::a customer reports a shop's phone number, and nothing sent leads to them`, `backend/tests/ItsNearby.IntegrationTests/ReportApiTests.cs::Only_a_public_shop_and_its_own_public_items_can_be_reported` | PASS |
| RPT-01 words are optional, but needed for a fraud and "something else" | ReqSec/02:443 | `web/src/components/report/ReportForm.test.tsx::%s needs words, and only the team reads them`, `backend/tests/ItsNearby.UnitTests/ReportTurnsTests.cs::A_fraud_and_something_else_need_ten_characters` | PASS |
| RPT-01.1 3 a day for a device, 10 for an address; repeats joined | ReqSec/01:639 | `backend/tests/ItsNearby.IntegrationTests/ReportApiTests.cs::A_device_has_three_a_day_repeats_too_and_an_address_its_own_limit` (the address's limit is set to 4 there; the default 10 is `ReportOptions.cs:26`), `backend/tests/ItsNearby.IntegrationTests/ReportApiTests.cs::People_are_counted_not_reports_and_a_repeat_replaces_the_persons_own_words` | PASS |
| RPT-01.2, AC-RPT-01 the shop sees what is wrong, never who said it | ReqSec/01:640, 647 | `backend/tests/ItsNearby.IntegrationTests/ShopReportTests.cs::A_shop_sees_what_is_wrong_how_many_say_so_and_the_day_and_nothing_else`, `backend/tests/ItsNearby.IntegrationTests/ReportApiTests.cs::No_table_holds_an_account_and_no_key_is_one_that_another_table_keeps` | PASS |
| RPT-02, DEC-093 items 2 and 4 the shop first, 3 days, then staff; a fraud to staff alone | ReqSec/01:641 | `backend/tests/ItsNearby.UnitTests/ReportTurnsTests.cs::An_ordinary_mistake_goes_to_the_shop_and_is_the_staffs_in_three_days`, `backend/tests/ItsNearby.IntegrationTests/ReportApiTests.cs::What_the_shop_isnt_asked_goes_to_staff_at_once`, `backend/tests/ItsNearby.IntegrationTests/ShopReportTests.cs::A_bad_answer_a_stale_one_and_one_about_a_fraud_are_refused` | PASS |
| RPT-02, SCR-WP-16 the shop answers once, from "Needs your attention" | ReqSec/02:649 | `web/e2e/reports.spec.ts::an owner answers what customers say, first in what needs attention`, `backend/tests/ItsNearby.IntegrationTests/ShopReportTests.cs::An_answer_closes_the_case_and_can_be_given_once` | PASS |
| RPT-02.1 three people outweigh the shop's word | ReqSec/01:642 | `backend/tests/ItsNearby.IntegrationTests/ShopReportTests.cs::Three_people_against_its_word_and_it_has_no_second_say`. "Three raise the priority at once" is left out on purpose (design §9; DEC-093 doesn't name it) | PASS |
| RPT-02.4 24 h for a fraud, 72 h for the rest; late ones counted | ReqSec/01:645 | `backend/tests/ItsNearby.UnitTests/ReportTurnsTests.cs::What_the_shop_isnt_asked_is_the_staffs_at_once`, `backend/tests/ItsNearby.IntegrationTests/ReportRetentionTests.cs::The_overdue_count_is_of_open_cases_past_the_staffs_time` | PASS |
| AD-06, AD-07 staff see whose turn and why, close it, ask again | ReqSec/02:759 | `backend/tests/ItsNearby.IntegrationTests/StaffReportTests.cs::Each_case_says_whose_turn_it_is_and_why`, `backend/tests/ItsNearby.IntegrationTests/StaffReportTests.cs::Staff_ask_the_shop_again_and_its_answer_comes_back_to_them`, `web/e2e/reports.spec.ts::staff see what needs them and why, and close a case` | PASS |
| OPS-01.1 audited; J10 nobody handles their own shop | ReqSec/01:757 | `backend/tests/ItsNearby.IntegrationTests/StaffReportTests.cs::Closing_a_case_is_audited_and_its_note_kept_encrypted`, `backend/tests/ItsNearby.IntegrationTests/StaffReportTests.cs::Staff_with_a_part_in_the_business_see_nothing_of_its_reports` | PASS |
| 05 §4 keys and words are purged | design §3 | `backend/tests/ItsNearby.IntegrationTests/ReportRetentionTests.cs::What_a_case_keeps_of_people_goes_when_its_time_is_over` | PASS |
| RPT-02.2, AC-RPT-02 staff correct a shop's facts | ReqSec/01:643, 648 | | OUT (ST-083, DEC-093 item 3) |
| RPT-02.3 hide, suspend, ban | ReqSec/01:644 | Suspending a shop and locking a person: ST-081. Reviews: ST-070. Suspending one item: see OPEN | OUT |

## ST-089 Lint and formatting in the build and CI

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| CS-14 an unused C# `using` fails the build | backlog row | `backend/Directory.Build.props` (`EnforceCodeStyleInBuild`, `GenerateDocumentationFile`, warnings as errors) and `.editorconfig` (`IDE0005` = warning); CI runs `dotnet build ItsNearby.slnx --no-restore -c Release` | PASS |
| CS-34 C# formatting and `using` order | backlog row | `.github/workflows/ci.yml::Formatting and import order` (`dotnet format --verify-no-changes`) | PASS |
| CS-14 web import order, unused imports | backlog row | `web/eslint.config.mjs` (`import/order`, `no-unused-vars` as errors); CI `pnpm lint`, `pnpm format:check` | PASS |
| CS-14 Dart import order | backlog row | `mobile/analysis_options.yaml` (`directives_ordering`); CI `flutter analyze` (fails on infos by default) and `dart format --set-exit-if-changed` | PASS |
| Existing files fixed in their own commit | backlog notes | commit 85d35722 (#121) lists it first | PASS |
| "Read the top of each file" gone from the developer skill | backlog notes | `Skill/developer/SKILL.md` no longer has it | PASS |
| An `.editorconfig` change runs every job | #121 | `Skill/devops/references/ci-paths.md` | PASS |
| ARC-08.3's other stages (OpenAPI diff, SAST, images, deploy) | ReqSec/03:212 | ST-084 | OUT |

## ST-090 Audit log

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| ARC-05.1 in the action's own transaction: no action without its row | ReqSec/03:161 | `backend/tests/ItsNearby.IntegrationTests/AuditLogTests.cs::A_caller_that_rolls_back_leaves_no_row`, `backend/tests/ItsNearby.IntegrationTests/AuditLogTests.cs::With_no_month_for_now_the_write_fails_and_so_does_the_callers_action` | PASS |
| ARC-05.2, OPS-01.1 rows can't be changed, deleted or truncated | ReqSec/03:162 | `backend/tests/ItsNearby.IntegrationTests/AuditLogTests.cs::A_row_can_not_be_changed_deleted_or_truncated_away`, `backend/tests/ItsNearby.IntegrationTests/AuditLogTests.cs::Each_month_of_the_migration_and_of_the_job_refuses_a_truncate` | PASS |
| ARC-05.2 the app's database role may only insert and read | same | | OUT (ST-084, DEC-039, launch D6) |
| ARC-05.3, OPS-01.1 the fields; a phone or email in a note masked; the IP only hashed | ReqSec/03:163, 01:757 | `backend/tests/ItsNearby.IntegrationTests/AuditLogTests.cs::A_write_stores_every_field_with_the_note_masked_and_the_user_agent_cut`, `backend/tests/ItsNearby.UnitTests/AuditRulesTests.cs::A_diff_value_that_nests_or_holds_free_text_is_refused`, `backend/tests/ItsNearby.UnitTests/RequestAuditActorsTests.cs::In_a_request_the_ip_is_hashed_with_the_pepper_and_the_request_correlation_id_is_kept` | PASS |
| OPS-01.1 kept 3 years; the worker makes months ahead | ReqSec/01:757 | `backend/tests/ItsNearby.IntegrationTests/AuditLogTests.cs::Maintenance_keeps_months_ahead_and_drops_those_past_three_years`, `backend/tests/ItsNearby.UnitTests/AuditRulesTests.cs::The_worker_registers_the_writer_and_the_daily_month_job` | PASS |
| First callers: role grants | the row | `backend/tests/ItsNearby.IntegrationTests/StaffRoleCommandTests.cs::A_grant_and_a_revoke_are_audited_as_system`, `backend/tests/ItsNearby.IntegrationTests/OwnerRoleGrantTests.cs::An_approved_claimant_becomes_owner_once` | PASS |
| First callers: step-up and sessions; DEC-038 an ordinary sign-in isn't audited (exactly one row after a sign-in and a step-up) | the row | `backend/tests/ItsNearby.IntegrationTests/IdentityAuditTests.cs::A_granted_step_up_is_audited_as_a_security_event_of_the_user`, `backend/tests/ItsNearby.IntegrationTests/IdentityAuditTests.cs::Reusing_a_rotated_refresh_token_audits_the_revoked_family` | PASS |
| First callers: account deletion and data file | the row | `backend/tests/ItsNearby.IntegrationTests/IdentityAuditTests.cs::A_new_deletion_or_export_request_is_audited_once_and_a_replay_adds_nothing`, `backend/tests/ItsNearby.IntegrationTests/AccountDeletionProcessingTests.cs::A_deletion_anonymises_the_account_right_away_and_keeps_only_the_retention_records` | PASS |
| First callers: a claim's moves and its evidence | design §1 | `backend/tests/ItsNearby.IntegrationTests/ClaimFollowUpApiTests.cs::An_answered_information_request_goes_back_to_review`, `backend/tests/ItsNearby.IntegrationTests/ClaimRetentionTests.cs::A_deleted_account_withdraws_its_open_claims_and_archives_its_drafts` | PASS |
| OPS-01.2 opened evidence is logged | ReqSec/01:758 | `backend/tests/ItsNearby.IntegrationTests/EvidenceViewerTests.cs::A_view_streams_the_file_once_through_the_api_and_is_audited` (ST-052) | PASS |
| AC-OPS-01 hiding a review is audited | ReqSec/01:765 | | OUT (ST-070) |
| AD-18, API-90.16 a page to read the log | ReqSec/02:770 | | OUT (the rest of ST-081, after the launch: DEC-071) |

## ST-091 Staff second factor

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| 01 §1.3 a second factor for MODERATOR and PLATFORM_ADMIN on every admin endpoint | ReqSec/01:116 | `backend/tests/ItsNearby.IntegrationTests/ConsentGateTests.cs::Every_admin_endpoint_needs_a_staff_role_on_top_of_the_gate`, `backend/tests/ItsNearby.IntegrationTests/ConsentGateTests.cs::Only_the_three_factor_endpoints_skip_the_staff_factor` | PASS |
| API-90.22/90.23 enrol with the code and a step-up | ReqSec/03:1694; DEC-040 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorTests.cs::A_moderator_enrols_with_a_code_and_a_step_up_and_then_reaches_staff_endpoints`; real run TC-J-005 | PASS |
| DEC-040 the enrolment code: once, its own person, 24 h | DEC-040 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorTests.cs::An_enrolment_code_works_once_for_its_own_staff_member_and_only_while_valid` | PASS |
| API-90.24 each sign-in needs a code; none used twice | ReqSec/03:1696 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorTests.cs::Each_new_sign_in_needs_a_code_and_a_used_code_is_not_taken_again` | PASS |
| At most 12 h, and 30 min idle | ReqSec/01:116; UX-AD-01; DEC-040 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorTests.cs::Verification_ends_after_30_idle_minutes_and_after_12_hours`, `backend/tests/ItsNearby.IntegrationTests/StaffFactorTests.cs::A_refresh_keeps_the_sessions_verification` | PASS |
| RFC 6238 codes, one step either side, later steps only | design §2 | `backend/tests/ItsNearby.UnitTests/TotpTests.cs::The_rfc_6238_vectors_give_their_codes`, `backend/tests/ItsNearby.UnitTests/TotpTests.cs::Only_a_step_later_than_the_last_used_one_is_accepted` | PASS |
| 5 wrong codes lock 15 min across sessions | ReqSec/03:1696 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorLockTests.cs::Five_wrong_codes_from_any_sessions_lock_the_factor_and_the_count_survives_each_refusal`, `backend/tests/ItsNearby.IntegrationTests/StaffFactorLockTests.cs::Two_wrong_codes_at_the_same_moment_both_count` | PASS |
| The third lock in 24 h holds until a reset, and alerts | ReqSec/03:1696; S-2, S-6 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorLockTests.cs::The_third_lock_in_24_hours_stays_until_a_reset`, `backend/tests/ItsNearby.IntegrationTests/StaffFactorLockTests.cs::The_lock_that_holds_until_a_reset_raises_an_alert` | PASS |
| Revoke ends access at once; a stolen session stays out | S-7 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorTests.cs::Revoking_a_factor_ends_staff_access_at_once`, `backend/tests/ItsNearby.IntegrationTests/StaffFactorTests.cs::A_session_verified_with_a_revoked_factor_stays_out_after_a_new_one_is_enrolled` | PASS |
| The last admin's needs `--force` | S-5 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorLockTests.cs::The_last_platform_admins_factor_is_revoked_only_with_force`; real run TC-J-013 | PASS |
| Two commands at once leave one open code | backlog:141 | `backend/tests/ItsNearby.IntegrationTests/StaffFactorRaceTests.cs::Two_issues_at_the_same_moment_leave_one_open_enrolment_code`, `backend/tests/ItsNearby.IntegrationTests/StaffFactorRaceTests.cs::A_second_open_enrolment_code_is_refused_by_the_database` | PASS |
| Web: QR and typed key, the code prompt, only admin return paths | design §1 slice 2 | `web/src/components/admin/AuthenticatorSetup.test.tsx::goes from the set-up and WhatsApp codes to the key, and finishes with a code`, `web/src/components/admin/AuthenticatorScreen.test.tsx::goes back to the admin page once the code is right`, `web/src/components/admin/AuthenticatorScreen.test.tsx::goes to the console's home when the return path isn't an admin page` | PASS |
| Audit: enrolled, locked, revoked, code issued | design §6 | The first test above and the lock test assert these rows | PASS |
| Audit: **`AUTH_LOGIN` for a staff sign-in** | DEC-038; design §6 | real run 2026-12-27: one `AUTH_LOGIN` row in `admin.audit_events` for each staff sign-in | PASS |
| The key stored **encrypted** ("no base32 seed in the row") | design §7; DB-00.9 | real run 2026-12-27: `identity.staff_factors.secret_ciphertext` holds 56 bytes, and the 20-byte key isn't among them | PASS |
| WebAuthn; role granting by API | DEC-040; ReqSec/01 §1.4 | | OUT (DEC-040 "later"; ST-102) |

## ST-092 Only our own scripts run

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| DEC-094.1 one policy, a new key per response, on every script; never stored | DEC-094; design §4.1–4.2 | `web/e2e/script-policy.spec.ts::one policy, a nonce on every script, never stored: ${shortOf(path)}` (24 addresses) | PASS |
| An injected script and `onerror` don't run (S-47) | design §1, §6 | `web/e2e/script-policy.spec.ts::doesn't run: ${shortOf(path)}`, `web/e2e/script-policy.spec.ts::would run with the response's nonce, so the test above can fail` | PASS |
| A visitor can't choose the key | design §4.1 | `web/e2e/script-policy.spec.ts::a nonce that the visitor sends isn't used` | PASS |
| No address without a policy; files may do nothing | design §4.3–4.4 | `web/src/middleware.test.ts::%s is a page: the middleware runs, and gives it a nonce`, `web/src/middleware.test.ts::%s isn't: it keeps the closed policy of next.config.ts` (read from the disk), `web/e2e/script-policy.spec.ts::what isn't a page may do nothing: ${path}` | PASS |
| Unknown addresses: a 404 that says so, any letter case | design §4.5 | `web/e2e/script-policy.spec.ts::an unknown address says so, and is a 404: ${path}` | PASS |
| DEC-094.2 the API's answers stay stored | DEC-094 | `web/e2e/script-policy.spec.ts::a page asks the API once in five minutes, however often it is opened` | PASS |
| The logo doesn't wait | design §4.6 | `web/e2e/script-policy.spec.ts::the logo leads home without waiting: its page was fetched ahead` | PASS |
| Nothing of ours is refused | design §5 | `web/e2e/watched.ts`: every e2e test fails on a refusal; the lint (`eslint.config.mjs:42`) refuses Playwright's own `test` | PASS |
| 05 §2 no framing or sniffing; https | ReqSec/05:51 | `web/e2e/security-headers.spec.ts::a customer page refuses framing and sniffing`, `web/src/lib/security-headers.test.ts::keeps a built site on https for a year, subdomains too (NFR-08)` | PASS |
| DEC-059: the consoles stay as strict | DEC-059.4 | `web/e2e/security-headers.spec.ts::a console page runs only scripts with its response's nonce, and still works` | PASS |
| The key survives Cloudflare; headers on a malformed address | design §5; S-1, S-2 | | OUT (ST-084) |

## ST-093 Files in an appeal

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| DEC-066 item 1 files are added to the rejected claim, then named by the appeal; staff see them | decision log, API-40.23 | `backend/tests/ItsNearby.IntegrationTests/ClaimAppealEvidenceTests.cs::Files_added_since_the_rejection_go_with_the_appeal_and_the_admin_sees_them`, `web/src/components/provider/claim/ClaimAppealFiles.test.tsx::sends the new files with the appeal, sorted, and says how many go` | PASS |
| DEC-066 item 2, PROV-02.3 five new files an appeal | API-40.19 | `backend/tests/ItsNearby.IntegrationTests/ClaimAppealEvidenceTests.cs::An_appeal_holds_five_new_files_whatever_the_claim_already_has` | PASS |
| DEC-066 item 3 files are optional; only new ones of one's own claim | API-40.23 | `backend/tests/ItsNearby.IntegrationTests/ClaimAppealEvidenceTests.cs::An_appeal_names_only_new_files_of_its_own_claim`, `web/src/components/provider/claim/ClaimAppealFiles.test.tsx::sends an appeal with no files, and says none go (DEC-066 item 3)` | PASS |
| DEC-066 item 4 five new files a reply | API-40.22 | `backend/tests/ItsNearby.IntegrationTests/ClaimAppealEvidenceTests.cs::A_reply_holds_five_new_files_since_its_request` | PASS |
| PROV-03.2 not after 30 days, a denial, or another's approval | ReqSec/01:387 | `backend/tests/ItsNearby.IntegrationTests/ClaimAppealEvidenceTests.cs::A_rejection_past_its_window_takes_no_files`, `backend/tests/ItsNearby.IntegrationTests/ClaimAppealEvidenceTests.cs::No_files_after_a_denied_appeal_or_once_another_claim_won` | PASS |
| API-40.19b a new file can be taken back until the appeal; one that staff opened stays | ReqSec/03:1586 | `backend/tests/ItsNearby.IntegrationTests/ClaimAppealEvidenceTests.cs::A_file_added_since_the_rejection_can_be_removed_until_the_appeal`, `backend/tests/ItsNearby.IntegrationTests/ClaimEvidenceRemovalTests.cs::A_file_staff_opened_stays` | PASS |
| AD-08 the reviewer sees which files are new | ReqSec/02:760 | `web/src/components/admin/verification/EvidencePanel.test.tsx::marks the open appeal's files as new and an earlier appeal's with its date (ST-093)` | PASS |
| DEC-068 a suspected fraud never shows which file wasn't believed | decision log | `backend/tests/ItsNearby.IntegrationTests/ClaimEvidenceStatusTests.cs::Suspected_fraud_never_shows_the_claimant_which_file_was_not_believed` | PASS |
| W-UX8, S-7 sending waits for the files | design §6.1 | `web/src/components/provider/claim/ClaimFilesBusy.test.tsx::while a file uploads, and until the claim shows it`, `mobile/test/features/provider/claim_appeal_waits_test.dart::W-UX8: the appeal waits for a file on its way, until the claim shows it` | PASS |
| §4.7 a retry is one attempt; other files are a new one | design | `web/src/components/provider/claim/ClaimAppealFiles.test.tsx::keeps the key for the same reason and files, and changes it when a file goes`, `mobile/test/features/provider/claim_appeal_files_test.dart::S-68: after a lost answer, other files with the same reason are a new attempt` | PASS |
| BUG-022, CS-45 the retention job waits on nobody | design §4.3 | `backend/tests/ItsNearby.IntegrationTests/ClaimRetentionTests.Locks.cs::A_removal_waiting_on_a_held_row_and_the_job_both_finish` | PASS |
| DEC-067 no limit on adding and removing again and again | decision log | nothing to test: the risk is accepted for R0 | OUT (DEC-067) |

## ST-096 English only at launch

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| DEC-071.4 no language switch, customer pages | DEC-071 | `web/src/lib/english-only.test.tsx::the customer header has no language switch`, `web/e2e/english-only.spec.ts::a Kannada browser gets English, with no language to switch to` | PASS |
| No switch, and English, on the provider pages, also for an account in Kannada | DEC-071 | `web/src/lib/english-only.test.tsx::are in English for %s with a Kannada browser, with no switch`, `web/e2e/english-only.spec.ts::the provider pages offer no other language` | PASS |
| `/kn` opens the same page in English (307) | backlog:147 | `web/e2e/english-only.spec.ts::/kn${path} opens the same page in English`, `web/src/lib/english-only.test.tsx::%s opens %s, for now only (307)` | PASS |
| Never leaves the site | backlog:147 | `web/src/lib/english-only.test.tsx::%s never leaves the site` | PASS |
| Search engines get English only | backlog:147 | `web/e2e/english-only.spec.ts::the sitemap lists no Kannada page`, `web/src/lib/english-only.test.tsx::links no Kannada page as an alternate, nor lists one in the sitemap` | PASS |
| Android in English on a Kannada phone | DEC-071 | `mobile/test/app_test.dart::ST-096: the app is in English on a phone set to Kannada` | PASS |
| Kannada comes back by one setting | backlog:147 | `web/src/lib/english-only.test.tsx::is both when the build says so`, `web/src/middleware.test.ts::gives a Kannada page one too, once Kannada is offered` | PASS |
| Searches typed in Kannada still work | backlog:147 | `backend/tests/ItsNearby.IntegrationTests/SearchApiTests.cs::Tap_repair_in_kannada_or_its_latin_spelling_finds_plumbers`, `mobile/test/core/search/search_suggestions_test.dart::or from 1 Kannada letter, however many code points it is made of` | PASS |
| A provider can still give a Kannada name | backlog:147 | `web/src/components/provider/branch/AddBranch.test.tsx::S-58: adds a service-area branch by its private address: no look-up, no point` | PASS |
| DEC-031 the code stays, no new Kannada work | DEC-031 | Nothing to test; `web/vitest.setup.ts:23` keeps the Kannada unit tests running | PASS |

## ST-098 A QR standee for each business

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| DEC-083 items 1 and 7, DEC-085 the words for each kind of business | decision log | `web/src/lib/standee.test.ts::what the standee says (DEC-083 items 1 and 7)` (15 cases), `web/src/components/provider/standee/Standee.test.tsx::draws the name, the verified label and the words for the business` | PASS |
| DEC-083 item 3 only a verified business, for a branch customers can see | decision log | `web/src/lib/standee.test.ts::is a verified business, for a branch customers can see`, `web/src/components/provider/standee/Standee.test.tsx::makes none for a business that isn't verified`, `web/src/components/provider/standee/Standee.test.tsx::isn't there for a branch of another business (S-57)` | PASS |
| DEC-083 item 4 one page, A5 or A4, printed or a PDF | decision log | `web/e2e/provider-standee.spec.ts::${option}: one page of that size, with the standee alone on it` | PASS |
| DEC-083 item 5 off until the switch and a real address are set | decision log | `web/src/lib/standee-site.test.ts::is none when %s`, `web/src/components/provider/standee/Standee.test.tsx::isn't there while standees are switched off` | PASS |
| DEC-083 item 6, SCR-MC-07 the code opens the branch by its id | decision log | `web/e2e/provider-standee.spec.ts::the code is read from the ${colorScheme} page, and leads to the branch`, `web/e2e/provider-standee.spec.ts::the address without a language and name leads to the shop's page`; real run TC-J2-008 | PASS |
| DEC-083 item 8 the approved drawing; long names stay on the paper | decision log | `web/e2e/provider-standee.spec.ts::a long name stays on the paper: ${name.slice(0, 24)}` | PASS (the owner approved its look) |
| PROV-01 (in the row) | | Nothing of PROV-01 is in this story | OUT (ST-050): take it from the row |

## ST-110 Rental offers

| Criterion (ID, a few words) | Source | Evidence | Result |
|---|---|---|---|
| RENT-01 the four rental categories have the rental fields, FIXED or STARTING_AT only | proposal; DEC-085 | `backend/tests/ItsNearby.IntegrationTests/RentalOfferTests.cs::Each_rental_category_defines_the_terms_and_takes_a_fixed_or_a_starting_rent` | PASS |
| RENT-02 a rent per hour, day, week or month, no other unit | design §2 | `backend/tests/ItsNearby.UnitTests/RentalRulesTests.cs::A_rent_is_per_hour_day_week_or_month`, `backend/tests/ItsNearby.UnitTests/RentalRulesTests.cs::Any_other_unit_is_refused`, `backend/tests/ItsNearby.IntegrationTests/RentalOfferTests.cs::A_rent_is_always_an_amount_for_a_period` | PASS |
| RENT-02 shortest rental 1 to 999 with its period, half of it refused by field | design §2 | `backend/tests/ItsNearby.UnitTests/RentalRulesTests.cs::The_shortest_rental_is_a_whole_number_from_1_to_999`, `backend/tests/ItsNearby.IntegrationTests/RentalOfferTests.cs::A_rent_without_a_period_and_a_shortest_rental_without_one_are_refused_by_field` | PASS |
| RENT-02 a customer reads rent, shortest rental, deposit, what to bring | design §3 | `backend/tests/ItsNearby.IntegrationTests/RentalOfferTests.cs::A_guest_reads_the_rent_and_the_terms_as_the_owner_wrote_them`, `web/src/app/[locale]/b/[branchPath]/o/[offerPath]/page.rental.test.tsx::says the rent, then the terms, then who rents it` | PASS |
| The owner's form sends the rent, its period and only the terms given | design §3 | `web/src/components/provider/catalog/editor/OfferEditorPage.rental.test.tsx::sends the rent, its period in both languages and only the terms given`, `web/e2e/rental-offers.spec.ts::an owner adds a scooter for rent by the day` | PASS |
| Changing the rent keeps the terms, and the reverse | design §1 | `backend/tests/ItsNearby.IntegrationTests/RentalOfferTests.cs::Changing_the_terms_keeps_the_rent_and_changing_the_rent_keeps_the_terms` | PASS |
| INV-01, RENT-05 the deposit is text; nothing to book or pay | row; design §3 | `web/e2e/rental-offers.spec.ts::a customer reads the rent, the terms and who rents it` (no book, reserve or pay button) | PASS |
| ADR-12 no phone number or link in a term | review T-2 | `backend/tests/ItsNearby.IntegrationTests/RentalOfferTests.cs::The_terms_hold_no_phone_number_and_no_link` | PASS |
| The terms aren't in the search text | design §2 | `backend/tests/ItsNearby.IntegrationTests/OfferDocumentSourceTests.cs::A_rentals_terms_are_not_searched` | PASS |
| A closed business shows no terms | design §3 | `web/src/app/[locale]/b/[branchPath]/o/[offerPath]/page.rental.test.tsx::shows no terms of a closed business, nor of an offer moved out of rentals` | PASS |
| An offer made before is asked for a period at its next save | design §4 | `web/src/components/provider/catalog/editor/OfferEditPage.rental.test.tsx::asks an offer made before for its period` | PASS |
| The QR standee says "Scan for rental prices" when everything is rental | DEC-085 | `web/src/lib/standee.test.ts::a bike rental (DEC-085)` proves the choice. No test reads the words, which are in `web/src/lib/copy-standee.ts`. The standee is off at launch (ST-098) | PASS (the words by reading) |
| SRCH-08.1 a STARTING_AT rent reads "Starting at", never a total | 02 SCR-MC-05; 01 §5.2 | `web/src/components/provider/catalog/editor/OfferEditorPage.rental.test.tsx::says a rent can be more, and takes that back`, `web/src/lib/offer-price.test.ts::Starting at ₹1,50,000` | PASS |
| SRCH-08.1 a filter by price type, and a price range | 02 SCR-MC-05, changed by DEC-026 item 9 (the range covers STARTING_AT too) | `backend/tests/ItsNearby.IntegrationTests/SearchFilterTests.cs::Filters_keep_only_what_matches_them` | OUT (ST-032, ST-035, ST-036), and passing there |

## ST-111 Rental availability

| Criterion | Source | Evidence | Result |
|---|---|---|---|
| RENT-03 one of three answers; a date after today, within a year | proposal; design §2 | `backend/tests/ItsNearby.UnitTests/RentalAvailabilityTests.cs::An_owner_says_one_of_three_things_of_a_rental`, `backend/tests/ItsNearby.UnitTests/RentalAvailabilityTests.cs::A_date_is_after_today_in_India_within_a_year_and_only_with_from_date` | PASS |
| RENT-03 blocked dates (optional) | proposal | none | OUT (DEC-086 item 4) |
| RENT-04, INV-06 "Available now" for 5 days, then never "available" | DEC-086 item 1, which replaces DEC-075's 1 day | `backend/tests/ItsNearby.IntegrationTests/RentalAvailabilityApiTests.cs::A_new_rental_says_nothing_until_its_owner_does_and_available_lasts_five_days`, `backend/tests/ItsNearby.UnitTests/RentalAvailabilityTests.cs::Available_is_current_for_the_window_to_its_exact_end_and_then_never_shown` | PASS |
| One due back never becomes available by itself | DEC-086 item 2 | `backend/tests/ItsNearby.UnitTests/RentalAvailabilityTests.cs::A_rental_due_back_doesnt_become_available_by_itself` | PASS |
| "Not available" stays | DEC-086 item 3 | `backend/tests/ItsNearby.UnitTests/RentalAvailabilityTests.cs::Not_available_stays_until_it_is_changed` | PASS |
| An earlier owner's word isn't shown | design §1 | `backend/tests/ItsNearby.IntegrationTests/RentalAvailabilityApiTests.cs::What_was_said_before_the_current_management_or_by_none_isnt_shown` | PASS |
| Only a rental has it; a stranger gets 404, an old page 412 | design §2 | `backend/tests/ItsNearby.IntegrationTests/RentalAvailabilityApiTests.cs::Only_a_rental_has_an_availability`, `backend/tests/ItsNearby.IntegrationTests/RentalAvailabilityApiTests.cs::A_stranger_cant_say_it_and_an_old_page_cant_overwrite_it` | PASS |
| CAT-06 a time of its own: a rent just set doesn't make it available | 01 §5.1 | the first API test above (a new rental with its rent reads NOT_CONFIRMED) | PASS |
| CAT-06 confirming one fact changes no other | 01 §5.4 "without other changes"; API-50.6 | real run 2026-12-27: giving the date changed `rental_confirmed_at` alone; changing the rent changed `price_confirmed_at` alone | PASS |
| The owner's list: one tap each, "Still available" once old | DEC-086 item 5 | `web/src/components/provider/catalog/CatalogPage.rental.test.tsx::says Not available in one tap, at the version shown`, `web/src/components/provider/catalog/CatalogPage.rental.test.tsx::asks again after five days, and one tap says it is still available`, `web/src/components/provider/catalog/CatalogPage.rental.test.tsx::takes a date after today within a year, and sends it only when saved` | PASS |
| The overview asks about them, five at most | design §4 | `web/src/components/provider/Overview.rental.test.tsx::are counted and asked about, each in its own words`, `web/src/components/provider/Overview.rental.test.tsx::show five, and lead to the rest`. "They come first" isn't asserted; since DEC-093 customers' reports stand above them | PASS |
| The API's list filter names exactly those | design §3 | `backend/tests/ItsNearby.IntegrationTests/RentalAvailabilityApiTests.cs::The_list_filter_names_exactly_the_rentals_that_read_as_not_confirmed_or_due_back` | PASS |
| The item's page says it in words, and to call when unsure | design §4 | `web/src/app/[locale]/b/[branchPath]/o/[offerPath]/page.rental.test.tsx::asks to call when its owner never said`, `web/e2e/rental-offers.spec.ts::a customer reads the rent, the terms and who rents it` | PASS |

## ST-112 Rentals in results and in a shop's list

| Criterion | Source | Evidence | Result |
|---|---|---|---|
| Card: rent with its period, availability, shortest rental, papers; no deposit | DEC-088 item 1 | `backend/tests/ItsNearby.IntegrationTests/RentalSearchTests.cs::A_card_says_what_its_owner_says_now_whatever_was_indexed`, `web/src/components/search/ResultCard.test.tsx::says it is available and since when, and what to bring`, `web/e2e/rental-offers.spec.ts::a rental in the results says if it can be had and what to bring (ST-112)` | PASS |
| INV-06 worked out at the answer, not when indexed; never "available" when it isn't | design §2 | the API test above (aged 6 days, no re-index); `web/src/components/search/ResultCard.test.tsx::never says available when it isn't: %o` | PASS |
| The shop's list and profile say it, of rentals only | DEC-088 item 1 | `backend/tests/ItsNearby.IntegrationTests/RentalSearchTests.cs::The_shops_list_and_its_profile_say_it_of_its_rentals_only`, `web/src/components/profile/ProfileOffers.test.tsx::says whether it can be had, beside its rent; no other item does` | PASS |
| One no longer public, or out of the rental categories, has no rental line | design §2 | `backend/tests/ItsNearby.IntegrationTests/RentalSearchTests.cs::Only_public_offers_in_a_rental_category_have_a_card` (an unknown id, a moved item) and, for the view it reads, `backend/tests/ItsNearby.IntegrationTests/PublicOfferViewTests.cs::Only_a_published_current_offer_of_a_public_branch_and_its_own_business_is_public` | PASS (in two halves; no test pauses an indexed rental: LIVE 3) |
| RENT-06 the profile: name, verified badge, public place, hours | proposal | `web/src/components/profile/ProfileView.test.tsx::shows the name, business, categories, verified badge, actions and sections`, `web/src/components/profile/ProfileSections.test.tsx::lists the week, a closed day as Closed` | PASS |
| RENT-06 the registrations a category requires | proposal | not built; no rental category requires one | OUT (ST-064, after C1) |
| RENT-07, INV-03 no address or point of a vehicle or home | proposal | `backend/tests/ItsNearby.ArchitectureTests/SearchContractTests.cs::Public_search_types_have_no_coordinate_or_address_fields_on_a_result`, `backend/tests/ItsNearby.ArchitectureTests/OfferContractTests.cs::No_public_offer_field_names_a_place_an_actor_or_a_providers_own_detail`, `backend/tests/ItsNearby.IntegrationTests/SearchCardPrivacyTests.cs::A_service_area_providers_card_holds_no_location` | PASS |
| RENT-08, INV-02 availability moves no card; no plan or payment reaches the ranking | DEC-088 item 2 | `backend/tests/ItsNearby.UnitTests/SearchServiceTests.cs::A_page_asks_for_its_rentals_once_and_shows_them_in_the_order_it_ranked`, `backend/tests/ItsNearby.ArchitectureTests/SearchContractTests.cs::Ranking_takes_no_plan_entitlement_or_payment_input` | PASS |
| RENT-08 the price doesn't move the default order | proposal | `backend/tests/ItsNearby.UnitTests/SearchRankingTests.cs::The_score_weighs_the_five_features_by_the_configured_weights` (match, distance, freshness, trust, quality) | PASS |
| No "Available now" filter | DEC-088 item 3 | `web/src/components/search/SearchControls.test.tsx::don't offer In stock only, which is off for R0 (DEC-026 item 5)` (no filter says "available") | PASS |

## ST-113 Rental words in search, and the honest empty answer

| Criterion | Source | Evidence | Result |
|---|---|---|---|
| RENT-10 "bike on rent", "car rent", "costume on hire" find who rents it out | proposal; 01 §3.2 5c | `backend/tests/ItsNearby.IntegrationTests/RentalQuerySeedTests.cs::A_rental_word_finds_who_rents_it_out` | PASS |
| RENT-10 "self drive"; other words are read as before | proposal; design §3 | `backend/tests/ItsNearby.IntegrationTests/RentalQuerySeedTests.cs::Anything_else_is_read_as_before` | PASS |
| Only the categories that rent it out are searched | design §4 | `backend/tests/ItsNearby.IntegrationTests/RentalSearchTests.cs::On_rent_finds_only_who_rents_it_out_and_a_home_only_businesses`, `backend/tests/ItsNearby.UnitTests/RentalQueryTests.cs::Only_who_rents_the_item_out_is_searched` | PASS |
| RENT-09, 08 §5 Q5 a home means PGs, hostels and service apartments | DEC-090 item 1 | `backend/tests/ItsNearby.UnitTests/RentalQueryTests.cs::A_home_is_found_as_a_business_and_said_to_be_a_home` | PASS |
| RENT-09 "No PG or rental business nearby yet", how far it looked, a way on | DEC-090 item 1 | `web/e2e/rental-search.spec.ts::a house on rent, with nobody nearby: an honest answer, and a way on` | PASS |
| A PG is found: the note that single homes aren't listed | design §5 | `web/e2e/rental-search.spec.ts::a house on rent, with a PG nearby: a note that single homes aren't listed` | PASS |
| Another item: "No business in “{category}” nearby yet", a wider search | design §5 | `web/e2e/rental-search.spec.ts::a bike on rent, with no shop nearby: whose category is empty, and a wider search` | PASS |
| With a filter on, the usual message | design §5 | `web/src/components/search/SearchResults.states.test.tsx::with a filter on, the filter may be why, so nothing is said of nearby` | PASS |
| No wrong "Did you mean" | design §3 | `backend/tests/ItsNearby.UnitTests/RentalQueryTests.cs::With_a_rental_word_no_category_is_guessed_at`, `backend/tests/ItsNearby.UnitTests/SearchSuggesterTests.cs::With_a_rental_word_no_name_is_guessed_at` | PASS |
| SRCH-03.2 a misspelt item is offered, never applied | design §3 | `backend/tests/ItsNearby.UnitTests/RentalQueryTests.cs::A_misspelt_item_is_offered_never_applied` | PASS |
| House agents aren't shown for "house on rent" | DEC-090 item 2 | the first seed test: its categories are exactly PGs and service apartments | PASS |
| Kannada rental words | DEC-090 item 3 | left out while Kannada is on hold | OUT (DEC-090) |

## ST-114 PG, hostel, co-living and service apartments

| Criterion | Source | Evidence | Result |
|---|---|---|---|
| 08 §5 Q5 a kind of room, rent by day, week or month, with sharing and who can stay | DEC-091 item 1 | `backend/tests/ItsNearby.IntegrationTests/StayOfferTests.cs::A_stay_takes_rooms_with_its_own_questions`, `backend/tests/ItsNearby.IntegrationTests/StayOfferTests.cs::A_room_has_no_rent_by_the_hour_and_says_its_sharing_and_who_can_stay` | PASS |
| Co-living is found under the PG category | DEC-091 item 2 | `backend/tests/ItsNearby.IntegrationTests/StayOfferTests.cs::Co_living_finds_the_same_category` | PASS |
| Service apartments: neither question | DEC-091 item 3 | `backend/tests/ItsNearby.IntegrationTests/StayOfferTests.cs::A_service_apartment_isnt_asked_who_can_stay_and_may_show_its_address`, `web/src/components/provider/catalog/editor/OfferEditorPage.stay.test.tsx::asks a service apartment neither, and calls its rent a rent` | PASS |
| Women only: refused where the address shows, storefront and hybrid | DEC-091 item 4 | `backend/tests/ItsNearby.IntegrationTests/StayOfferTests.cs::A_room_for_women_is_refused_where_the_address_is_shown_and_no_other_is` (create, draft, edit), `backend/tests/ItsNearby.UnitTests/StayRulesTests.cs::A_room_for_women_needs_a_branch_that_shows_only_its_area` | PASS |
| Women only: refused by a copy too | design §3 | `backend/tests/ItsNearby.IntegrationTests/StayOfferTests.cs::A_copy_is_checked_against_the_branch_it_goes_to` | PASS |
| A branch's location type can't change later | design §3 | `backend/tests/ItsNearby.IntegrationTests/BranchApiTests.cs::A_patch_changes_what_it_names_at_the_version_read` (its `typeChange`) | PASS |
| LOC-05, RENT-07 no address, point, distance or Directions anywhere | DEC-091 item 4; AC-LOC-05 | `backend/tests/ItsNearby.IntegrationTests/StayOfferTests.cs::A_search_card_says_who_can_stay_and_never_how_far_a_womens_PG_is`, `backend/tests/ItsNearby.UnitTests/StayPlacesTests.cs::A_stay_that_shows_only_its_area_names_its_own_locality_and_nothing_it_is_found_in`, `web/e2e/stay.spec.ts::a customer reads a women-only PG's rooms, its area, and no address` (the page's source too) | PASS |
| LOC-05.2 its search radius isn't drawn around the private address | ST-051 §15.2 | `backend/tests/ItsNearby.IntegrationTests/BranchServiceAreaApiTests.cs::A_service_area_providers_radius_is_drawn_around_its_locality_never_its_home` | PASS |
| The approved screens: form, card, room, PG page | DEC-091 item 1 | `web/e2e/stay.spec.ts::an owner adds a double sharing room for women, by the month`, `web/e2e/stay.spec.ts::a room in the results says who can stay, and to call for the address`, `web/e2e/stay.spec.ts::a customer reads a room: who can stay, what is included, and who runs it` | PASS |
| Adding a branch asks what customers see of the address | design §4 | `web/src/components/provider/branch/AddBranch.stay.test.tsx::sends an area-only branch with the address kept private` | PASS |
| Two rooms of a kind need two names | design §4 | `web/src/components/provider/catalog/editor/OfferEditorPage.stay.test.tsx::tells a second room of the same name to take another, at the name` | PASS |
| RENT-05, INV-01 nothing to book or pay | proposal | the room's e2e test above (no book, reserve or pay button) | PASS |
| The registration a PG may need | DEC-091 item 5 | not built | OUT (ST-064, C1) |
