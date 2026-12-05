-- ST-022, DEC-011: the home's cluster shortcuts are admin-managed data (ReqSec/08 §4 G-4, 02 SCR-MC-03). A cluster
-- with a rank (1-8) is a shortcut; NULL means it is not. Ranks are unique, so the home order is never ambiguous.
ALTER TABLE taxonomy.clusters
  ADD COLUMN home_shortcut_rank smallint
    CONSTRAINT ck_clusters_home_shortcut_rank CHECK (home_shortcut_rank BETWEEN 1 AND 8);
CREATE UNIQUE INDEX ux_clusters_home_shortcut_rank
  ON taxonomy.clusters(home_shortcut_rank) WHERE home_shortcut_rank IS NOT NULL;

-- Build default (provisional, DEC-011): the six 08 §5 Q15 recruitment clusters, then the two most frequent everyday
-- needs outside them. Admins change these later (API-90.10).
UPDATE taxonomy.clusters c
SET home_shortcut_rank = shortcut.home_shortcut_rank
FROM (VALUES
  ('HOME_SERVICES', 1), ('APPLIANCE_REPAIR', 2), ('ELECTRICAL_HARDWARE', 3), ('EVERYDAY_RETAIL', 4),
  ('CLASSES_LEARNING', 5), ('CLOTHING_TEXTILES', 6), ('AUTOMOTIVE', 7), ('BEAUTY_WELLNESS', 8)
) AS shortcut(code, home_shortcut_rank)
WHERE c.code = shortcut.code;
