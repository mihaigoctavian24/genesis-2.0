-- Reference data every installation needs. The initial migration runs once, so plain INSERTs suffice.
-- Ids are fixed constants (UUID version 7 layout) so that the same rows exist in every environment.
-- The institution row is a placeholder completed by the initialisation command (name, short name, domains).
-- The first administrator and the first general-secretariat account are created by that command, not here.

INSERT INTO genesis.institution (id, name, short_name, time_zone, default_language, allowed_email_domains, settings)
VALUES ('00000000-0000-0000-0000-000000000001', 'Universitatea', 'U', 'Europe/Bucharest', 'ro',
        '{}',
        '{"override_approvers": ["general_secretariat"],
          "thread_due": {"planning": "P3D", "teaching": "PT24H"},
          "message_retention_after_archive": "P2Y"}');

INSERT INTO genesis.room_feature_definition (key, label_ro, label_en, value_type, options, sort_order) VALUES
    ('projector',  'Videoproiector',                  'Projector',          'boolean', NULL, 10),
    ('pcs',        'Calculatoare',                    'Computers',          'integer', NULL, 20),
    ('os',         'Sistem de operare',               'Operating system',   'enum',    '["windows","linux","macos"]', 30),
    ('video_conf', 'Videoconferință',                 'Video conferencing', 'boolean', NULL, 40),
    ('accessible', 'Acces persoane cu dizabilități',  'Accessible',         'boolean', NULL, 50),
    ('smartboard', 'Tablă inteligentă',               'Smartboard',         'boolean', NULL, 60);

-- Institution engine profiles. The GA parameters are the defaults of the engine configuration table; the soft
-- weights S1..S14 are starting values that the calibration on real data replaces.
INSERT INTO genesis.engine_profile (id, faculty_id, name, mode, ga_config, weights, is_default) VALUES
    ('019b3c00-0000-7000-8000-000000000101', NULL, 'Echilibrat', 'generate',
     '{"TimeBudgetSeconds": 300, "Islands": 8, "PopulationPerIsland": 128, "OffspringPerGeneration": 16, "LocalSearchMoves": 200}',
     '{"S1": 10, "S2": 8, "S3": 6, "S4": 5, "S5": 4, "S6": 5, "S7": 6, "S8": 3, "S9": 5, "S10": 3, "S11": 2, "S12": 4, "S13": 3, "S14": 5}',
     true),
    ('019b3c00-0000-7000-8000-000000000102', NULL, 'Început de semestru', 'generate',
     '{"TimeBudgetSeconds": 600, "Islands": 8, "PopulationPerIsland": 128, "OffspringPerGeneration": 16, "LocalSearchMoves": 200}',
     '{"S1": 5, "S2": 4, "S3": 3, "S4": 5, "S5": 2, "S6": 2.5, "S7": 3, "S8": 3, "S9": 5, "S10": 3, "S11": 2, "S12": 4, "S13": 1.5, "S14": 5}',
     false),
    ('019b3c00-0000-7000-8000-000000000103', NULL, 'Replanificare', 'replan',
     '{"TimeBudgetSeconds": 300, "Islands": 8, "PopulationPerIsland": 128, "OffspringPerGeneration": 16, "LocalSearchMoves": 200}',
     '{"S1": 10, "S2": 8, "S3": 6, "S4": 5, "S5": 4, "S6": 5, "S7": 6, "S8": 3, "S9": 5, "S10": 3, "S11": 20, "S12": 4, "S13": 3, "S14": 5}',
     false);

-- Model time grids with 80-minute sessions: bachelor full-time (Mon-Fri), master evening (Mon-Fri),
-- bachelor reduced-attendance (Sat-Sun).
INSERT INTO genesis.time_grid (id, name, tick_minutes, day_window, start_times) VALUES
    ('019b3c00-0000-7000-8000-000000000201', 'Licență IF, 80 min', 10,
     '{"1": ["08:30","19:20"], "2": ["08:30","19:20"], "3": ["08:30","19:20"], "4": ["08:30","19:20"], "5": ["08:30","19:20"]}',
     '["08:30","10:00","11:30","13:30","15:00","16:30","18:00"]'),
    ('019b3c00-0000-7000-8000-000000000202', 'Master seral, 80 min', 10,
     '{"1": ["16:30","20:50"], "2": ["16:30","20:50"], "3": ["16:30","20:50"], "4": ["16:30","20:50"], "5": ["16:30","20:50"]}',
     '["16:30","18:00","19:30"]'),
    ('019b3c00-0000-7000-8000-000000000203', 'Licență IFR, 80 min', 10,
     '{"6": ["09:00","17:50"], "7": ["09:00","17:50"]}',
     '["09:00","10:30","12:00","13:30","15:00","16:30"]');
