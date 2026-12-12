-- BUG-010 (NFR-05, SRCH-02): a Kannada word with a plural or case ending is another word to itsnearby_simple, so
-- "ವೈರ್" missed "ವೈರ್‌ಗಳು" (wires) and "ಹಣ್ಣಿನ" (of fruit) missed "ಹಣ್ಣು" (fruit). A search now also looks for the
-- stem of each one-word Kannada form as a prefix (SearchSql.Keywords): one known ending taken off, then a final vowel
-- sign, so "ಹಣ್ಣಿನ" and "ಹಣ್ಣು" both read "ಹಣ್ಣ" and "ಹಣ್ಣ:*" finds either. The query side only: the documents and
-- their index are unchanged, so nothing is rebuilt and an older API simply doesn't call this. A stem under 3
-- characters is no prefix (too many words share it). The endings are a first list for a fluent reader to extend
-- (05 §9, launch item A6). Zero-width (non-)joiners, which Kannada keyboards put inside words ("ವೈರ್‌ಗಳು"), are
-- taken out of the stem so that the prefix matches either spelling.
CREATE FUNCTION search.kannada_stem_prefix(word text) RETURNS tsquery
  LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
  RETURN (
    SELECT CASE WHEN char_length(stem.text) >= 3
      THEN to_tsquery('public.itsnearby_simple', '''' || stem.text || ''':*') END
    FROM (SELECT regexp_replace(
            regexp_replace(translate(word, U&'\200C\200D', ''),
              '(ಗಳಲ್ಲಿ|ಗಳನ್ನು|ಗಳಿಗೆ|ಗಳಿಂದ|ಗಳು|ಗಳ|ದಲ್ಲಿ|ನಲ್ಲಿ|ಯಲ್ಲಿ|ವನ್ನು|ಯನ್ನು|ನ್ನು|ಕ್ಕೆ|ಿಗೆ|ಿಂದ|ಿನ)$', ''),
            '[ಾ-ೌ]$', '') AS text
          WHERE word ~ U&'^[\0C80-\0CFF\200C\200D]+$') AS stem);
