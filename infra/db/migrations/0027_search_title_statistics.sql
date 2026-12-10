-- ST-034, DEC-025: fewer statistics on the titles a search is compared with. To estimate how many titles resemble a
-- typed word, the planner works out a word similarity for every value it keeps of trigram_text: by default up to 100
-- common values and a histogram of 101. On 5 lakh documents that took more than a third of each search statement's
-- planning: 6.9 ms on average, 4.3 ms with a target of 10, and no less with a lower one.
-- The estimate gets coarser: Postgres gives a histogram this small about a tenth of the weight and takes its default,
-- 1 % of the titles, for the rest (for all of it under 10 values). No plan of the load test's searches changed.
ALTER TABLE search.search_documents ALTER COLUMN trigram_text SET STATISTICS 10;
ANALYZE search.search_documents (trigram_text);
