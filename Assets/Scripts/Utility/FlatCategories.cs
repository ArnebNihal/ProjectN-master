using UnityEngine;
using UnityEditor;
using Newtonsoft.Json;
using DaggerfallConnect.Arena2;
using System;
using System.Collections.Generic;
using System.IO;

namespace DaggerfallWorkshop.Utility
{
    public class FlatCategories
    {
        public static int[] regionsWithPeculiarStuff = { 0, 1, 16, 23, 26, 32, 34 };

        // This should work like this: insert province code and IndexStartType and returns the
        // start and end index of that fauna type in that region.
        // public static Dictionary<int, (int, int)[]> provincialStartEnd = new Dictionary<int, (int, int)[]>();
        // {
        //     { (0, 2), (2, 6), (7, 7), (8, 11) },    // High Rock
        //     { (0, 3), (2, 5), (6, 7), (8, 12) },    // Hammerfell
        //     { (0, 2), (2, 5), (-1, -1), (6, 7) },   // Skyrim
        //     { (0, 2), (2, 4), (-1, -1), (5, 6) },   // Morrowind
        //     { (0, 2), (2, 5), (-1, -1), (6, 7) },   // Sumurset
        //     { (0, 2), (2, 4), (-1, -1), (5, 6) },   // Valenwood
        //     { (2, 2), (2, 4), (-1, -1), (5, 6) },   // Elsweyr
        //     { (2, 2), (2, 4), (-1, -1), (5, 6) },   // Black Marsh
        //     { (0, 2), (2, 5), (-1, -1), (6, 7) }    // Cyrodiil            
        // };

        // public static Dictionary<int, (int, int)[]> regionalStartEnd = new Dictionary<int, (int, int)[]>();
        // {
        //     { (-1, -1), (-1, -1), (0, 2), (-1, -1) },   // Alik'r
        //     { (-1, -1), (-1, -1), (0, 0), (-1, -1) },   // Dragontail
        // };

        public enum IndexStartType
        {
            Pet,                // This indicate those animals that can be placed around the location individually (cats, dogs, but camels too)
            Livestock,
            Wild,
            NotToRandomise
        }

        public static Dictionary<int, (int, int)[]> InitialiseProvincialStartEnd()
        {
            string path = Path.Combine(DaggerfallUnity.Instance.MapsPath, "provincialStartEnd.json");
            if (Arena2Overlay.FileExists(path))
            {
                try
                {
                    Dictionary<int, (int, int)[]> data = JsonConvert.DeserializeObject<Dictionary<int, (int, int)[]>>(Arena2Overlay.ReadAllText(path));
                    if (data != null && data.Count > 0)
                        return data;
                }
                catch (Exception ex)
                {
                    Debug.LogWarningFormat("FlatCategories: could not parse provincialStartEnd.json ({0}); using built-in defaults.", ex.Message);
                }
            }

            // Built-in fallback matching the original province fauna ranges.
            // Keys are province indices (0 = High Rock through 8 = Cyrodiil), plus -1 as a safe fallback.
            Dictionary<int, (int, int)[]> defaults = new Dictionary<int, (int, int)[]>();
            defaults[-1] = new (int, int)[] { (0, 2), (2, 6), (-1, -1), (8, 11) };
            defaults[0] = new (int, int)[] { (0, 2), (2, 6), (7, 7), (8, 11) };  // High Rock
            defaults[1] = new (int, int)[] { (0, 3), (2, 5), (6, 7), (8, 12) };  // Hammerfell
            defaults[2] = new (int, int)[] { (0, 2), (2, 5), (-1, -1), (6, 7) }; // Skyrim
            defaults[3] = new (int, int)[] { (0, 2), (2, 4), (-1, -1), (5, 6) }; // Morrowind
            defaults[4] = new (int, int)[] { (0, 2), (2, 5), (-1, -1), (6, 7) }; // Sumurset
            defaults[5] = new (int, int)[] { (0, 2), (2, 4), (-1, -1), (5, 6) }; // Valenwood
            defaults[6] = new (int, int)[] { (2, 2), (2, 4), (-1, -1), (5, 6) }; // Elsweyr
            defaults[7] = new (int, int)[] { (2, 2), (2, 4), (-1, -1), (5, 6) }; // Black Marsh
            defaults[8] = new (int, int)[] { (0, 2), (2, 5), (-1, -1), (6, 7) }; // Cyrodiil
            return defaults;
        }

        public static Dictionary<int, (int, int)[]> InitialiseRegionalStartEnd()
        {
            string path = Path.Combine(DaggerfallUnity.Instance.MapsPath, "regionalStartEnd.json");
            if (Arena2Overlay.FileExists(path))
            {
                try
                {
                    Dictionary<int, (int, int)[]> data = JsonConvert.DeserializeObject<Dictionary<int, (int, int)[]>>(Arena2Overlay.ReadAllText(path));
                    if (data != null && data.Count > 0)
                        return data;
                }
                catch (Exception ex)
                {
                    Debug.LogWarningFormat("FlatCategories: could not parse regionalStartEnd.json ({0}); using built-in defaults.", ex.Message);
                }
            }

            // No regional fauna overrides when the optional data file is absent.
            Dictionary<int, (int, int)[]> defaults = new Dictionary<int, (int, int)[]>();
            for (int i = -1; i <= 8; i++)
                defaults[i] = new (int, int)[] { (-1, -1), (-1, -1), (-1, -1), (-1, -1) };
            return defaults;
        }
        
        public static (int, int)[][][][] InitialiseBillboardType()
        {
           Debug.Log("Initialising billboard types");

            (int, int)[][][][] billboardType = new (int, int)[][][][] {
                new (int, int)[][][] {                  // [0][...][...][...]:  People
                    new (int, int)[][] {                // [0][0][...][...]:    Beggars
                        new (int, int)[] { (182, 21), (182, 29), (182, 30), (182, 31), (184, 27) }, // [0][0][0][...]: Breton
                        new (int, int)[] { },                                                       // [0][0][1][...]: Redguard
                        new (int, int)[] { (182, 21), (182, 29), (182, 30), (182, 31), (184, 27) }, // [0][0][2][...]: Nord
                        new (int, int)[] { },                                                       // [0][0][3][...]: Dunmer
                        new (int, int)[] { (184, 27) },                                             // [0][0][4][...]: Altmer
                        new (int, int)[] { },                                                       // [0][0][5][...]: Bosmer
                        new (int, int)[] { },                                                       // [0][0][6][...]: Khajiit
                        new (int, int)[] { (1307, 0), (1307, 4) },                                  // [0][0][7][...]: Argonian
                        new (int, int)[] { (182, 21), (182, 29), (182, 30), (182, 31) },            // [0][0][8][...]: Imperial
                        new (int, int)[] { }                                                        // [0][0][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][1][...][...]: Underground, Criminals, Homeless
                        new (int, int)[] { (182, 13), (186, 30), }, // [0][1][0][...]: Breton
                        new (int, int)[] { },                                                       // [0][1][1][...]: Redguard
                        new (int, int)[] { (186, 30), },            // [0][1][2][...]: Nord
                        new (int, int)[] { },                                                       // [0][1][3][...]: Dunmer
                        new (int, int)[] { },                                                       // [0][1][4][...]: Altmer
                        new (int, int)[] { },                                                       // [0][1][5][...]: Bosmer
                        new (int, int)[] { },                                                       // [0][1][6][...]: Khajiit
                        new (int, int)[] { },                                             // [0][1][7][...]: Argonian
                        new (int, int)[] { (182, 13), },            // [0][1][8][...]: Imperial
                        new (int, int)[] { (10019, 0) }                                             // [0][1][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][2][...][...]: Children
                        new (int, int)[] { (182, 4), (182, 38), (182, 42), (182, 52), (182, 53), (186, 5) },                // [0][2][0][...]: Breton
                        new (int, int)[] { (182, 38), (182, 43), (184, 15), (1200, 6) },                                    // [0][2][1][...]: Redguard
                        new (int, int)[] { (182, 42), (182, 53), (186, 5) },                                                // [0][2][2][...]: Nord
                        new (int, int)[] { },                                                                               // [0][2][3][...]: Dunmer
                        new (int, int)[] { },                                                                               // [0][2][4][...]: Altmer
                        new (int, int)[] { },                                                                               // [0][2][5][...]: Bosmer
                        new (int, int)[] { (10014, 5) },                                                                    // [0][2][6][...]: Khajiit
                        new (int, int)[] { },                                                                               // [0][2][7][...]: Argonian
                        new (int, int)[] { (182, 4), (182, 38), (182, 43), (182, 52), (184, 15) },                          // [0][2][8][...]: Imperial
                        new (int, int)[] { (10012, 1), (10012, 4), (10012, 5), (10012, 10), (10017, 3), (10018, 4) },       // [0][2][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][3][...][...]: Commoners - Men
                        new (int, int)[] { (182, 0), (182, 14), (182, 16), (182, 17), (182, 19), (182, 22), (182, 23), (182, 24), (182, 25), (182, 35), 
                                            (182, 39), (182, 46), (182, 54), (182, 55), (184, 20), (184, 2), (184, 21), (184, 24), (184, 25), (184, 34), (195, 11), (197, 1), (346, 6), (1200, 15), (1200, 17), (1352, 0), (10012, 11), },    // [0][3][0][...]: Breton
                        new (int, int)[] { (182, 18), (182, 19), (182, 20), (182, 35), (182, 46), (184, 17), (184, 24), (1200, 4), (1200, 8), (1200, 10), (10012, 12), (10012, 18), (10012, 19), },               // [0][3][1][...]: Redguard
                        new (int, int)[] { (182, 0), (182, 16), (182, 17), (184, 20), (184, 25), (197, 1), (1200, 15), (1200, 17), (10012, 11), (10012, 20)},     // [0][3][2][...]: Nord
                        new (int, int)[] { (1300, 3), (1300, 6), (1300, 7), (1300, 8), (1300, 10), },                        // [0][3][3][...]: Dunmer
                        new (int, int)[] { (182, 54), (1200, 15), (1301, 2), (1301, 3), },                        // [0][3][4][...]: Altmer
                        new (int, int)[] { (182, 54), (1200, 15), (1302, 1), (1302, 3), },                        // [0][3][5][...]: Bosmer
                        new (int, int)[] { (1304, 2), (1304, 3), (1304, 5), (1305, 0), (1306, 0), (1306, 1) },                        // [0][3][6][...]: Khajiit
                        new (int, int)[] { (10013, 1), (10013, 2) },                        // [0][3][7][...]: Argonian (these two are actually tagged as vampires by Ninelan, but since I'm in sore need of Argonian commoners, I'll use them until there aren't other options)
                        new (int, int)[] { (182, 0), (182, 14), (182, 18), (182, 22), (182, 23), (182, 24), (182, 25), (182, 35), (182, 39), (182, 54), 
                                           (184, 2), (184, 20), (184, 21), (346, 6), (1200, 15), },     // [0][3][8][...]: Imperial
                        new (int, int)[] { }    // [0][3][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][4][...][...]: Commoners - Women
                        new (int, int)[] { (182, 12), (182, 26), (182, 44), (182, 45), (182, 47), (182, 56), (183, 17), (184, 22), (184, 23), (184, 26), (184, 28), (184, 29), (184, 33), (186, 12), (334, 5), (1200, 14), (1200, 19), (1352, 4) },              // [0][4][0][...]: Breton
                        new (int, int)[] { (183, 15), (184, 1), (184, 18), (184, 30), (184, 32), (1200, 5), (1200, 7), (1200, 9), (1200, 11), (1200, 12), (10012, 15), },              // [0][4][1][...]: Redguard
                        new (int, int)[] { (182, 12), (182, 26), (182, 47), (184, 22), (184, 23), (184, 29), (1200, 19), },              // [0][4][2][...]: Nord
                        new (int, int)[] { (1300, 9), (10012, 16), },              // [0][4][3][...]: Dunmer
                        new (int, int)[] { (184, 28), (10011, 5), (10011, 6), (10012, 13), },              // [0][4][4][...]: Altmer
                        new (int, int)[] {},              // [0][4][5][...]: Bosmer
                        new (int, int)[] { (10012, 14), (10012, 17), },              // [0][4][6][...]: Khajiit
                        new (int, int)[] {},              // [0][4][7][...]: Argonian
                        new (int, int)[] { (184, 33), (186, 12), (182, 44), (182, 45), (184, 1), (184, 26), (1200, 14), (1200, 19), },              // [0][4][8][...]: Imperial
                        new (int, int)[] { (10011, 2), (10012, 6), (10012, 7), (10012, 8), (10012, 9), },              // [0][4][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][5][...][...]: Innkeeper
                        new (int, int)[] { (182, 3), (184, 16), (346, 1), (186, 1), (186, 2), },               // [0][5][0][...]: Breton
                        new (int, int)[] { (182, 1), },               // [0][5][1][...]: Redguard
                        new (int, int)[] { (182, 2), (186, 1), (186, 2), },               // [0][5][2][...]: Nord
                        new (int, int)[] { (1300, 5), },               // [0][5][3][...]: Dunmer
                        new (int, int)[] { (1301, 4), },               // [0][5][4][...]: Altmer
                        new (int, int)[] { (1302, 2), },               // [0][5][5][...]: Bosmer
                        new (int, int)[] { },               // [0][5][6][...]: Khajiit
                        new (int, int)[] { },               // [0][5][7][...]: Argonian
                        new (int, int)[] { (184, 16), },               // [0][5][8][...]: Imperial
                        new (int, int)[] { },               // [0][5][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][6][...][...]: Waitress
                        new (int, int)[] { (182, 11), },                             // [0][2][0][...]: Breton
                        new (int, int)[] {},                             // [0][2][1][...]: Redguard
                        new (int, int)[] {},                             // [0][2][2][...]: Nord
                        new (int, int)[] { (1300, 0), },                             // [0][2][3][...]: Dunmer
                        new (int, int)[] {},                             // [0][2][4][...]: Altmer
                        new (int, int)[] { (1302, 0), },                             // [0][2][5][...]: Bosmer
                        new (int, int)[] { (1304, 4), },                             // [0][2][6][...]: Khajiit
                        new (int, int)[] { (1307, 5), },                             // [0][2][7][...]: Argonian
                        new (int, int)[] { (182, 11), },                             // [0][2][8][...]: Imperial
                        new (int, int)[] {},                             // [0][2][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][7][...][...]: Cook
                        new (int, int)[] { (182, 7), (182, 8), },                                // [0][7][0][...]: Breton
                        new (int, int)[] { (1200, 46 ), },                                // [0][7][1][...]: Redguard
                        new (int, int)[] { (186, 1), },                                // [0][7][2][...]: Nord
                        new (int, int)[] {},                                // [0][7][3][...]: Dunmer
                        new (int, int)[] {},                                // [0][7][4][...]: Altmer
                        new (int, int)[] {},                                // [0][7][5][...]: Bosmer
                        new (int, int)[] {},                                // [0][7][6][...]: Khajiit
                        new (int, int)[] {},                                // [0][7][7][...]: Argonian
                        new (int, int)[] { (182, 8), },                                // [0][7][8][...]: Imperial
                        new (int, int)[] { (10017, 2), (10017, 7)},                                // [0][7][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][8][...][...]: Jester
                        new (int, int)[] { (182, 5), (182, 6), },                                // [0][8][0][...]: Breton
                        new (int, int)[] {},                                // [0][8][1][...]: Redguard
                        new (int, int)[] { (182, 5), (182, 6), },                                // [0][8][2][...]: Nord
                        new (int, int)[] {},                                // [0][8][3][...]: Dunmer
                        new (int, int)[] {},                                // [0][8][4][...]: Altmer
                        new (int, int)[] { (182, 5), (182, 6), },                                // [0][8][5][...]: Bosmer
                        new (int, int)[] {},                                // [0][8][6][...]: Khajiit
                        new (int, int)[] {},                                // [0][8][7][...]: Argonian
                        new (int, int)[] { (182, 5), (182, 6), },                                // [0][8][8][...]: Imperial
                        new (int, int)[] {},                                // [0][8][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][9][...][...]: Musicians & Entertainers
                        new (int, int)[] { (182, 37), (182, 49), (182, 50), (182, 51), (182, 52), (182, 53), (184, 3), (1200, 51), },                                // [0][9][0][...]: Breton
                        new (int, int)[] { (182, 36), (1200, 2), (10014, 3), },                                // [0][9][1][...]: Redguard
                        new (int, int)[] { (184, 3), (182, 53), },                                // [0][9][2][...]: Nord
                        new (int, int)[] {},                                // [0][9][3][...]: Dunmer
                        new (int, int)[] {},                                // [0][9][4][...]: Altmer
                        new (int, int)[] {},                                // [0][9][5][...]: Bosmer
                        new (int, int)[] {},                                // [0][9][6][...]: Khajiit
                        new (int, int)[] {},                                // [0][9][7][...]: Argonian
                        new (int, int)[] { (182, 37), (182, 49), (182, 50), (184, 3), },                                // [0][9][8][...]: Imperial
                        new (int, int)[] { (10018, 3), (10018, 4), },                                // [0][9][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][10][...][...]: Knights
                        new (int, int)[] { (183, 2), (183, 3), (183, 4), (1200, 25), (1200, 26), (1200, 27), (1200, 28), (1200, 29), (1200, 30), (1200, 31), (1200, 32), (1200, 33), (1200, 34), (1200, 35), (1200, 36), (1200, 37), (1200, 38), },                // [0][10][0][...]: Breton
                        new (int, int)[] { (1200, 22), (1200, 23), (1200, 24), (1200, 39), (1200, 40), (1200, 41), (1200, 42), (1200, 45), },                // [0][10][1][...]: Redguard
                        new (int, int)[] {},                // [0][10][2][...]: Nord
                        new (int, int)[] {},                // [0][10][3][...]: Dunmer
                        new (int, int)[] {},                // [0][10][4][...]: Altmer
                        new (int, int)[] {},                // [0][10][5][...]: Bosmer
                        new (int, int)[] {},                // [0][10][6][...]: Khajiit
                        new (int, int)[] {},                // [0][10][7][...]: Argonian
                        new (int, int)[] { (183, 2), (183, 3), (183, 4), },                // [0][10][8][...]: Imperial
                        new (int, int)[] { (1303, 3), (10016, 1), (10016, 2), (10016, 3), (10016, 4), },                // [0][10][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][11][...][...]: Noblemen
                        new (int, int)[] { (180, 3), (182, 15), (183, 5), (183, 6), (183, 13), (183, 16), (183, 20), (195, 21), (197, 4), (1200, 13), (334, 1), (334, 17), (334, 18), (334, 19), (346, 7), (346, 21), },                // [0][11][0][...]: Breton
                        new (int, int)[] { (180, 2), (183, 0), (183, 7), (183, 10), (183, 20), (184, 0), (184, 4), (197, 9), (334, 0), (357, 1), (357, 3), (357, 7) },                // [0][11][1][...]: Redguard
                        new (int, int)[] { (183, 6), (197, 4), },                // [0][11][2][...]: Nord
                        new (int, int)[] { (346, 16), },                // [0][11][3][...]: Dunmer
                        new (int, int)[] { (10011, 7), },                // [0][11][4][...]: Altmer
                        new (int, int)[] {},                // [0][11][5][...]: Bosmer
                        new (int, int)[] {},                // [0][11][6][...]: Khajiit
                        new (int, int)[] {},                // [0][11][7][...]: Argonian
                        new (int, int)[] { (182, 15), (183, 5), (183, 16), (195, 21), (197, 9), (1200, 13), },                // [0][11][8][...]: Imperial
                        new (int, int)[] { (10011, 0), (10011, 1), (183, 19) },                // [0][11][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][12][...][...]: Mages
                        new (int, int)[] { (177, 0), (177, 1), (177, 3), (177, 4), (182, 40), (182, 41), (1200, 16), (1200, 18), (1200, 21), },                    // [0][12][0][...]: Breton
                        new (int, int)[] { (177, 2), },                    // [0][12][1][...]: Redguard
                        new (int, int)[] { (177, 3), (1200, 16), },                    // [0][12][2][...]: Nord
                        new (int, int)[] { (1300, 2), },                    // [0][12][3][...]: Dunmer
                        new (int, int)[] { (177, 0), (1301, 0), },                    // [0][12][4][...]: Altmer
                        new (int, int)[] { (177, 4), },                    // [0][12][5][...]: Bosmer
                        new (int, int)[] { (1306, 2), },                    // [0][12][6][...]: Khajiit
                        new (int, int)[] { (1307, 6), },                    // [0][12][7][...]: Argonian
                        new (int, int)[] { (177, 4), (182, 40), (182, 41), (1200, 18), },                    // [0][12][8][...]: Imperial
                        new (int, int)[] { (10015, 1), (10015, 2), (10015, 3), (10015, 4), },                    // [0][12][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][13][...][...]: Necromancers - Guard
                        new (int, int)[] { (178, 0), (178, 1), },                // [0][13][0][...]: Breton
                        new (int, int)[] { (178, 0), },                // [0][13][1][...]: Redguard
                        new (int, int)[] {},                // [0][13][2][...]: Nord
                        new (int, int)[] {},                // [0][13][3][...]: Dunmer
                        new (int, int)[] {},                // [0][13][4][...]: Altmer
                        new (int, int)[] {},                // [0][13][5][...]: Bosmer
                        new (int, int)[] {},                // [0][13][6][...]: Khajiit
                        new (int, int)[] {},                // [0][13][7][...]: Argonian
                        new (int, int)[] { (178, 1), },                // [0][13][8][...]: Imperial
                        new (int, int)[] {},                // [0][13][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][14][...][...]: Necromancers - Dancers and Faithful
                        new (int, int)[] { (178, 2), (178, 3), (178, 4), (178, 5), (178, 6), (179, 0), (179, 1), (179, 2), (179, 3), (179, 4), },                // [0][14][0][...]: Breton
                        new (int, int)[] {},                // [0][14][1][...]: Redguard
                        new (int, int)[] {},                // [0][14][2][...]: Nord
                        new (int, int)[] {},                // [0][14][3][...]: Dunmer
                        new (int, int)[] { (178, 2), (178, 3), },                // [0][14][4][...]: Altmer
                        new (int, int)[] { (178, 2), (178, 3), },                // [0][14][5][...]: Bosmer
                        new (int, int)[] {},                // [0][14][6][...]: Khajiit
                        new (int, int)[] {},                // [0][14][7][...]: Argonian
                        new (int, int)[] { (178, 2), (178, 3), (178, 5), (178, 6), },                // [0][14][8][...]: Imperial
                        new (int, int)[] {},                // [0][14][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][15][...][...]: Dark Brotherhood - Guard
                        new (int, int)[] { (176, 5), },                // [0][2][0][...]: Breton
                        new (int, int)[] { (176, 5), },                // [0][2][1][...]: Redguard
                        new (int, int)[] { (176, 5), },                // [0][2][2][...]: Nord
                        new (int, int)[] { (176, 5), },                // [0][2][3][...]: Dunmer
                        new (int, int)[] { (176, 5), },                // [0][2][4][...]: Altmer
                        new (int, int)[] { (176, 5), },                // [0][2][5][...]: Bosmer
                        new (int, int)[] {},                // [0][2][6][...]: Khajiit
                        new (int, int)[] { (1307, 3), },                // [0][2][7][...]: Argonian
                        new (int, int)[] { (176, 5), },                // [0][2][8][...]: Imperial
                        new (int, int)[] { (176, 5), },                // [0][2][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][16][...][...]: Dark Brotherhood - Dancers and Faithful
                        new (int, int)[] { (176, 0), (176, 1), (176, 2), (176, 3), (176, 4), (176, 6), },                // [0][16][0][...]: Breton
                        new (int, int)[] {},                // [0][16][1][...]: Redguard
                        new (int, int)[] {},                // [0][16][2][...]: Nord
                        new (int, int)[] {},                // [0][16][3][...]: Dunmer
                        new (int, int)[] { (176, 4), },                // [0][16][4][...]: Altmer
                        new (int, int)[] { (176, 0), (176, 1), (176, 2), },                // [0][16][5][...]: Bosmer
                        new (int, int)[] {},                // [0][16][6][...]: Khajiit
                        new (int, int)[] {},                // [0][16][7][...]: Argonian
                        new (int, int)[] { (176, 0), (176, 1), (176, 2), (176, 3), (176, 4), },                // [0][16][8][...]: Imperial
                        new (int, int)[] {},                // [0][16][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][17][...][...]: Noblewomen
                        new (int, int)[] { (182, 9), (182, 27), (183, 11), (183, 14), (183, 21), (184, 5), (185, 14), (334, 4), (334, 10), (346, 17), },                // [0][17][0][...]: Breton
                        new (int, int)[] { (182, 10), (183, 1), (183, 8), (183, 9), (183, 18), (1200, 49), (1200, 3), (1200, 50), (334, 21), (357, 15) },                // [0][17][1][...]: Redguard
                        new (int, int)[] { (180, 0), (180, 1), (182, 9), (183, 21), (184, 5), (184, 19), (197, 7), (197, 8), },                // [0][17][2][...]: Nord
                        new (int, int)[] { (1300, 4), (10011, 4), (346, 0), (346, 11), (346, 22), },                // [0][17][3][...]: Dunmer
                        new (int, int)[] { (180, 1), (197, 8), (1301, 1), (10011, 5), (10011, 6), },                // [0][17][4][...]: Altmer
                        new (int, int)[] {},                // [0][17][5][...]: Bosmer
                        new (int, int)[] {},                // [0][17][6][...]: Khajiit
                        new (int, int)[] {},                // [0][17][7][...]: Argonian
                        new (int, int)[] { (182, 27), },                // [0][17][8][...]: Imperial
                        new (int, int)[] { (10011, 2), (10011, 3), },                // [0][17][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][18][...][...]: Prostitutes
                        new (int, int)[] { (182, 34), (182, 48), (182, 57), (182, 58), (184, 6), (184, 7), (184, 8), (184, 10), (184, 11), (184, 13), (1352, 1), (1352, 2), (1352, 3) },                // [0][18][0][...]: Breton
                        new (int, int)[] { (184, 9), (184, 12), (184, 14), (1350, 0), (1350, 1) },                // [0][18][1][...]: Redguard
                        new (int, int)[] { (184, 6), (184, 7), (184, 8), (184, 10), (184, 11), (184, 13), },                // [0][18][2][...]: Nord
                        new (int, int)[] { (1200, 20), },                // [0][18][3][...]: Dunmer
                        new (int, int)[] {},                // [0][18][4][...]: Altmer
                        new (int, int)[] {},                // [0][18][5][...]: Bosmer
                        new (int, int)[] { (1304, 1), (1305, 1), },                // [0][18][6][...]: Khajiit
                        new (int, int)[] { (1308, 0), },                // [0][18][7][...]: Argonian
                        new (int, int)[] {},                // [0][18][8][...]: Imperial
                        new (int, int)[] { (1303, 0), (1303, 1), (1303, 2), (10012, 2), (10012, 3), (10018, 0), (10018, 1), (10018, 2), },                // [0][18][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][19][...][...]: Smiths
                        new (int, int)[] { (182, 59), },                // [0][19][0][...]: Breton
                        new (int, int)[] {},                // [0][19][1][...]: Redguard
                        new (int, int)[] { (177, 5), },                // [0][19][2][...]: Nord
                        new (int, int)[] {},                // [0][19][3][...]: Dunmer
                        new (int, int)[] {},                // [0][19][4][...]: Altmer
                        new (int, int)[] {},                // [0][19][5][...]: Bosmer
                        new (int, int)[] {},                // [0][19][6][...]: Khajiit
                        new (int, int)[] {},                // [0][19][7][...]: Argonian
                        new (int, int)[] {},                // [0][19][8][...]: Imperial
                        new (int, int)[] { (10017, 0), },                // [0][19][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][20][...][...]: Temple
                        new (int, int)[] { (181, 0), (181, 1), (181, 2), (181, 3), (181, 4), (181, 5), (181, 6), (181, 7), (182, 28), (182, 32), (182, 33), (183, 12), },                // [0][20][0][...]: Breton
                        new (int, int)[] { (1200, 47), (1351, 0), (1351, 1), (1351, 2), (1351, 3), (1351, 4), (1351, 5), (1351, 6), (10014, 6), (10014, 7), (10014, 8), (10014, 9), (10014, 10), (10014, 11), (10014, 12), },                // [0][20][1][...]: Redguard
                        new (int, int)[] { (181, 1), (181, 4), },                // [0][20][2][...]: Nord
                        new (int, int)[] { (1300, 1), },                // [0][20][3][...]: Dunmer
                        new (int, int)[] { (181, 0), (181, 1), (181, 5), (181, 7), },                // [0][20][4][...]: Altmer
                        new (int, int)[] { (181, 0), (181, 5), (181, 6), (181, 7), (182, 28), (182, 33), },                // [0][20][5][...]: Bosmer
                        new (int, int)[] { (1304, 0),  (10014, 0), (10014, 4), (10014, 5), },                // [0][20][6][...]: Khajiit
                        new (int, int)[] { (1307, 2), (10014, 1), (10014, 2), },                // [0][20][7][...]: Argonian
                        new (int, int)[] { (181, 0), (181, 2), (181, 3), (181, 5), (181, 6), (181, 7), (182, 28), (182, 32), (182, 33), (183, 12), },                // [0][20][8][...]: Imperial
                        new (int, int)[] {},                // [0][20][9][...]: Orc
                    },
                    new (int, int)[][] {                // [0][21][...][...]: Slaves
                        new (int, int)[] { (184, 31), (186, 31), (186, 32) },            // [0][21][0][...]: Breton
                        new (int, int)[] {},
                        new (int, int)[] { (184, 31), (186, 31), (186, 32) },            // [0][21][2][...]: Nord
                        new (int, int)[] {},
                        new (int, int)[] {},
                        new (int, int)[] {},
                        new (int, int)[] {},
                        new (int, int)[] { (1307, 1) },                                  // [0][21][7][...]: Argonian
                        new (int, int)[] { (184, 31), (186, 31), (186, 32) },            // [0][21][8][...]: Imperial
                        new (int, int)[] {},
                    }
                },
                new (int, int)[][][] {          // [1][...][...][...]: Interior
                    new (int, int)[][] {            // [1][0][...][...]: Clothing
                        new (int, int)[] { (204, 1), (204, 2), },       // [1][0][0][...]: Ground
                        new (int, int)[] { (204, 3), (204, 4), (204, 5), (204, 6), (204, 7), (204, 8), (10027, 6), (10027, 7), (10027, 8), (10027, 9), (10027, 10), },                            // [1][0][1][...]: Shelf/Table
                        new (int, int)[] { (204, 0), },                            // [1][0][2][...]: Both
                        new (int, int)[] { (211, 43), (211, 44), (211, 45), (211, 46), },   // [1][0][3][...]: Hanging Cloths
                    },
                    new (int, int)[][] {            // [1][1][...][...]: Containers
                        new (int, int)[] { (198, 2), (205, 0), (205, 17), (205, 18), (205, 19), (205, 20), (205, 29), (205, 30), (218, 0), (218, 1), (218, 2), (218, 3), (10024, 2), (10025, 3), },                 // [1][1][0][...]: Ground Containers
                        new (int, int)[] { (205, 36), (211, 2), (205, 41), },                                                // [1][1][1][...]: Shelf/Table Containers
                        new (int, int)[] { (205, 8), (205, 9), (205, 10), (205, 44), },                 // [1][1][2][...]: Both
                    },
                    new (int, int)[][] {            // [1][2][...][...]: Equipment
                        new (int, int)[] { (211, 12), (211, 13), (211, 14), },                                  // [1][2][0][...]: Ground Equipment
                        new (int, int)[] { (204, 9), (205, 42), (207, 3), (207, 4), (207, 5), (207, 6), (207, 7), (207, 8), (207, 12), (207, 13), (207, 14), (207, 15), (207, 16), },             // [1][2][1][...]: Shelf/Table Equipment
                        new (int, int)[] { (207, 9), (207, 10), (207, 11), },                                   // [1][2][2][...]: Both
                        new (int, int)[] { (207, 0), (207, 1), (207, 2), },    // [1][2][3][...]: Need accurate placement, probably better to keep them out of randomisation
                    },
                    new (int, int)[][] {            // [1][3][...][...]: Food
                        new (int, int)[] { (213, 0), (213, 1), (10021, 0), (10021, 1), (10021, 2), (10021, 3), (10021, 4), (10021, 14), (10021, 15), (20050, 7), (20050, 21), },           // [1][3][0][...]: Fruits
                        new (int, int)[] { (211, 31), (211, 40), (10021, 11), (20050, 4), (20050, 6), (20050, 10), },         // [1][3][1][...]: Large food
                        new (int, int)[] { (211, 8), (211, 9), (211, 10), (211, 41), (211, 42), },         // [1][3][2][...]: Fish
                        new (int, int)[] { (211, 11), (20050, 8), (20050, 11), (20050, 13), (20050, 14), (56790, 4), (56790, 5), (56790, 8), (56790, 9), (56790, 10), (56790, 11), (56790, 12), (56790, 13), (56790, 14), },                    // [1][3][3][...]: Hanging Food
                        new (int, int)[] { (10021, 5), (10021, 6), (10021, 7), (10021, 8), (10021, 9), (10021, 10), (20050, 5), },            // [1][3][4][...]: Cheese
                        new (int, int)[] { (10021, 12), (10021, 13), (20050, 0), },            // [1][3][5][...]: Plated food
                        new (int, int)[] { (10021, 16), (10021, 17), (10024, 3), (10024, 4), (56790, 6),  (56790, 16), },            // [1][3][6][...]: Vegetables (I know tomatoes are technically fruits, but I'm putting them here nonetheless. Fight me!)
                        new (int, int)[] { (20050, 12), (56790, 7), },     // [1][3][7][...]: Misc un-plated food
                        new (int, int)[] { (20050, 17), (20050, 18), (20050, 19), (20050, 20), (20051, 5), (20051, 7), }     // [1][3][8][...]: Jars
                    },
                    new (int, int)[][] {            // [1][4][...][...]: Housing
                        new (int, int)[] { (200, 14), (20016, 0), },                    // [1][4][0][...]: Chairs
                        new (int, int)[] { (218, 4), (10027, 3), },                     // [1][4][1][...]: Kitchen Tools
                        new (int, int)[] { (200, 18), (1210, 24), (56790, 26), },          // [1][4][2][...]: Bedroom Ground
                        new (int, int)[] { (218, 6), },                     // [1][4][3][...]: Hanging Kitchen Tools
                        new (int, int)[] { (205, 11), (205, 12), (205, 13), (205, 14), (205, 15), (205, 16), (1210, 10), (1210, 11), (1210, 12), (1210, 13), (20050, 2), (20050, 3), (20050, 9), (56790, 3), },     // [1][4][4][...]: Bottles
                        new (int, int)[] { (200, 0), (200, 1), (200, 2), (200, 3), (200, 4), (200, 5), (200, 6), (20014, 0), (20051, 0), (56790, 1), }, // [1][4][5][...]: Cups
                        new (int, int)[] { (254, 11), (254, 12), (254, 26), (254, 27), (254, 28), (254, 29), (254, 30), (254, 31), (254, 32), (254, 33), (432, 19), },  // [1][4][6][...]: Flowers
                        new (int, int)[] { (200, 11), (200, 13), (20014, 1), (20014, 2), },     // [1][4][7][...]: Pillows
                        new (int, int)[] { (211, 48), (216, 4), (216, 5), (254, 56), },     // [1][4][8][...]: Jewelry
                        new (int, int)[] { (211, 57), },                    // [1][4][9][...]: Wall Stuff
                        new (int, int)[] { (10025, 2), (10025, 4), (56790, 2), (56790, 17), },                                      // [1][4][10][...]: Ground Stuff
                        new (int, int)[] { (211, 23), (211, 24), (211, 25), (213, 6), (10027, 0), (20051, 9), },                    // [1][4][11][...]: Table/Shelf Stuff
                        new (int, int)[] { (213, 2), (213, 3), (213, 4), (213, 5), (10027, 4), (56790, 24), },                                                        // [1][4][12][...]: Both
                        new (int, int)[] { (213, 13), (213, 14), },                                 // [1][4][13][...]: Hanging Stuff
                        new (int, int)[] { (10027, 6), (10027, 7), (10027, 8), (10027, 9), (10027, 10), },            // [1][4][14][...]: Sheets and towels
                        new (int, int)[] { (10021, 18), (10021, 19), (10021, 20), (10021, 21), (10021, 22), 
                                           (10021, 23), (10021, 24), (10021, 25), (10021, 26), (10021, 27), 
                                           (10021, 28), (10021, 29), (10021, 30), (10021, 31), (10021, 32), 
                                           (10021, 33), (10021, 34), (10021, 35), (10021, 36), (10021, 37), 
                                           (10021, 38), (10021, 39), (10027, 11), (10027, 12), (10027, 13), 
                                           (10027, 14), (10027, 16), (10027, 17), (10027, 18), (10027, 19), 
                                           (10027, 20), (20051, 3), (20051, 4), },        // [1][4][15][...]: Mugs
                        new (int, int)[] { (10027, 15), (10027, 21), (10027, 22), },     // [1][4][16][...]: Tubs
                        new (int, int)[] { (20051, 1), (20051, 2), (20051, 8), }     // [1][4][17][...]: Empty plates
                    },
                    new (int, int)[][] {            // [1][5][...][...]: Laboratory
                        new (int, int)[] { (208, 4), (1230, 1), (20010, 2), (20010, 10), },                                 // [1][5][0][...]: Ground tools
                        new (int, int)[] { (205, 1), (205, 2), (205, 3), (205, 4), (205, 5), (205, 6), (205, 7), 
                                           (205, 31), (205, 32), (205, 33), (205, 34), (205, 35), (205, 43), (211, 55), (254, 0), 
                                           (254, 1), (254, 2), (254, 3), (254, 4), (254, 5), (254, 6), (254, 7), (254, 8), 
                                           (254, 9), (254, 10), (254, 13), (254, 14), (254, 15), (254, 16), (254, 17), 
                                           (254, 18), (254, 19), (254, 20), (254, 21), (254, 22), (254, 23), (254, 24), 
                                           (254, 25), (254, 34), (254, 36), (254, 37), (254, 38), (254, 39), (254, 40), 
                                           (254, 41), (254, 42), (254, 43), (254, 44), (254, 45), (254, 46), (254, 47), (254, 48), 
                                           (254, 49), (254, 50), (254, 51), (254, 52), (254, 53), (254, 54), (254, 55), (254, 57), 
                                           (254, 58), (254, 59), (254, 60), (254, 61), (254, 62), (254, 63), (254, 64), 
                                           (254, 65), (254, 66), (254, 67), (254, 68), (254, 69), (254, 70), (254, 71), 
                                           (208, 0), (208, 1), (208, 2), (208, 3), (208, 5), (208, 6), (211, 1), (253, 41), 
                                           (20010, 0), (20010, 1), (20010, 3), (20010, 4), (20010, 5), (20010, 6), (20010, 7), 
                                           (20010, 8), (20010, 9), (20010, 11), (20010, 12), (20102, 11), (20102, 12), (20102, 13), (20102, 14), },   // [1][5][1][...]: Desk tools
                    },
                    new (int, int)[][] {            // [1][6][...][...]: Toys and (rich) kids stuff
                        new (int, int)[] { (211, 21), (211, 37), (211, 38), (211, 39)},                            // [1][6][0][...]: Ground Stuff
                        new (int, int)[] {},            // [1][6][1][...]: Table Stuff
                        new (int, int)[] { (10027, 1), },            // [1][6][2][...]: Both
                    },
                    new (int, int)[][] {            // [1][7][...][...]: Religious
                        new (int, int)[] {},                                                       // [1][7][0][...]: Ground Stuff
                        new (int, int)[] { (211, 47), (211, 49), (211, 50), (211, 51), (211, 52), (211, 53), (10028, 4), 
                                           (20000, 0), (20000, 1), (20000, 2), (20000, 3), (20000, 4), (20000, 5), (20000, 6), (20000, 7), (20000, 8), 
                                           (20001, 0), (20001, 1), (20001, 2), (20001, 3), (20001, 4), (20001, 5), (20001, 6), (20001, 7), (20001, 8), 
                                           (20002, 0), (20002, 1), (20002, 2), (20002, 3), (20002, 4), (20002, 5), (20002, 6), (20002, 7), (20002, 8),
                                           (20003, 0), (20003, 1), (20003, 2), (20003, 3), (20003, 4), (20003, 5), (20003, 6), (20003, 7), (20003, 8),
                                           (20004, 0), (20004, 1), (20004, 2), (20004, 3), (20004, 4), (20004, 5), (20004, 6), (20004, 7), (20004, 8), },                            // [1][7][1][...]: Table Stuff
                        new (int, int)[] { (202, 5), (202, 6), },                                                       // [1][7][1][...]: Both
                    },
                    new (int, int)[][] {            // [1][8][...][...]: Statues
                        new (int, int)[] { (1230, 2), },                                        // [1][8][0][...]: Akatosh
                        new (int, int)[] { (97, 0), (97, 9), (1230, 3), (1230, 4), },                             // [1][8][1][...]: Arkay
                        new (int, int)[] { (97, 12), (1230, 9), },                                         // [1][8][2][...]: Dibella
                        new (int, int)[] { (97, 6), (97, 7), (97, 8), (1230, 6), (1230, 7), (1230, 8), },                        // [1][8][3][...]: Julianos
                        new (int, int)[] { (97, 13), (97, 14), (97, 15), (97, 16), (97, 17), (1230, 13), (1230, 14), (1230, 15), (1230, 16), (1230, 17), }, // [1][8][4][...]: Kynareth
                        new (int, int)[] { (1230, 10), (1230, 11), },                           // [1][8][5][...]: Mara
                        new (int, int)[] { (97, 3), },                                          // [1][8][6][...]: Stendarr
                        new (int, int)[] { (97, 1), (97, 18), (97, 19), (97, 20), (97, 21), (1230, 18), (1230, 19), (1230, 20), (1230, 21), (1230, 22), },  // [1][8][7][...]: Zenithar
                        new (int, int)[] { (97, 2), (97, 4), (97, 5), (97, 10), (97, 11), (1230, 12), },    // [1][8][8][...]: Unidentified statues
                    },
                    new (int, int)[][] {            // [1][9][...][...]: Tools
                        new (int, int)[] { (211, 35), (212, 7), (214, 8), (214, 10), (214, 5), },                                        // [1][9][0][...]: Ground Tools
                        new (int, int)[] { (214, 12), (214, 13), (214, 14), (214, 15), (211, 36), },                                                 // [1][9][1][...]: Table Tools
                        new (int, int)[] { (214, 6), (214, 7), (214, 9), },                                                 // [1][9][2][...]: Both
                    },
                    new (int, int)[][] {            // [1][10][...][...]: Treasure
                        new (int, int)[] { (205, 24), (205, 25), (205, 26), (216, 35), (216, 37), (216, 42), (216, 47), },      // [1][10][0][...]: Ground Treasure
                        new (int, int)[] { (216, 3), (216, 6), (216, 7), (216, 8), (216, 9), (216, 10), (216, 11), (216, 12), (216, 13), (216, 14), (216, 15), (216, 16), (216, 17), (216, 18), (216, 19), (216, 21), (216, 30), (216, 34), },                             // [1][10][1][...]: Shelf/Table Treasure
                        new (int, int)[] { (205, 21), (205, 22), (205, 23), (216, 0), (216, 2), (216, 20), (216, 22), (216, 23), (216, 24), (216, 25), (216, 26), (216, 27), (216, 28), (216, 29), (216, 31), (216, 32), (216, 33), (216, 38), (216, 39), (216, 41), (216, 43), (216, 44), (216, 45), (216, 46), },      // [1][10][2][...]: Both
                    },
                    new (int, int)[][] {            // [1][11][...][...]: Library
                        new (int, int)[] { (209, 15), },            // [1][11][0][...]: Ground stuff
                        new (int, int)[] { (209, 2), (209, 3), (209, 4), (209, 5), (209, 6), (209, 7), (209, 8), (209, 9), (209, 10), (1210, 0), (1210, 1), (1210, 2), (1210, 3), (1210, 4), (10570, 0), (10571, 0), (10571, 1), (10571, 2), (10571, 3), },            // [1][11][1][...]: Desk Stuff
                        new (int, int)[] { (209, 0), (209, 1), (209, 11), (209, 12), (209, 13), (209, 14), (216, 40), },            // [1][11][2][...]: Both
                    },
                    new (int, int)[][] {            // [1][12][...][...]: Medical Stuff
                        new (int, int)[] {},            // [1][12][0][...]: Ground Stuff
                        new (int, int)[] { (211, 0), },            // [1][12][1][...]: Table Stuff
                        new (int, int)[] {},            // [1][12][2][...]: Both
                    },
                    new (int, int)[][] {            // [1][13][...][...]: Labourer
                        new (int, int)[] { (200, 15), (200, 16), (200, 17), (214, 0), (214, 1), },            // [1][13][0][...]: Ground
                        new (int, int)[] { (214, 2), (214, 3), (10027, 2), },            // [1][13][1][...]: Table/Shelf
                        new (int, int)[] { (214, 4), (214, 11), },            // [1][13][2][...]: Both
                        new (int, int)[] { (211, 34), },            // [1][13][3][...]: Hanging Stuff
                        new (int, int)[] { (211, 20), (211, 30), }, // [1][13][4][...]: Training Stuff
                        new (int, int)[] { (10022, 4), (20017, 0), (20017, 1), (20017, 2), (20017, 3), (20017, 4), (20017, 5), },            // [1][13][5][...]: Artist Stuff
                    },
                    new (int, int)[][] {            // [1][14][...][...]: Light Sources
                        new (int, int)[] { (210, 0), (210, 1), (210, 6), (210, 14), (210, 15), (210, 19), (210, 20), (210, 21), (20101, 10), },            // [1][14][0][...]: Ground
                        new (int, int)[] { (210, 2), (210, 3), (210, 4), (210, 5), },            // [1][14][1][...]: Table/Shelf
                        new (int, int)[] {},            // [1][14][2][...]: Both
                        new (int, int)[] { (210, 7), (210, 9), (210, 10), (210, 23), },            // [1][14][3][...]: Hanging lights - big
                        new (int, int)[] { (210, 8), (210, 11), (210, 12), (210, 13), (210, 22), (210, 26), (210, 27), },            // [1][14][4][...]: Hanging lights - small
                        new (int, int)[] { (210, 24), (210, 25), },            // [1][14][5][...]: Hanging lights - long
                        new (int, int)[] { (20100, 0), (20010, 2), (20100, 4), (20100, 6), (20100, 10), (20100, 11), },    // [1][14][6][...]: Hanging lights - fancy 
                        new (int, int)[] { (210, 16), (210, 17), (210, 18), },            // [1][14][7][...]: Walled lights
                        new (int, int)[] { (210, 28), (210, 29), },            // [1][14][8][...]: Street lamps
                    },
                    new (int, int)[][] {            // [1][15][...][...]: Dungeon decorations
                        new (int, int)[] { (202, 0), (202, 1), (202, 2), (202, 3), (202, 4), (206, 2), (206, 7), (206, 9), (206, 10), (206, 11), (206, 12), (206, 13), (206, 15), (206, 16), (206, 17), (206, 18), (206, 22), (206, 23), (206, 25), (206, 27), (211, 26), (211, 27), (211, 32), },        // [1][15][0][...]: Ground stuff
                        new (int, int)[] {},            // [1][15][1][...]: Table/Shelf stuff
                        new (int, int)[] {},            // [1][15][2][...]: Both
                        new (int, int)[] {},            // [1][15][3][...]: Altar Stuff
                        new (int, int)[] { (206, 14), (206, 35), },            // [1][15][4][...]: Ground/Altar
                        new (int, int)[] { (206, 26), (206, 36), (211, 4), (211, 5), (211, 6), (211, 7), (211, 22), (211, 28), (211, 33), },            // [1][15][5][...]: Hanging stuff
                        new (int, int)[] { (206, 8), (206, 29), (206, 30), (206, 31), (206, 32), },            // [1][15][6][...]: Bones
                        new (int, int)[] { (213, 7), (213, 8), (213, 9), (213, 10), },            // [1][15][7][...]: Ceiling roots
                        new (int, int)[] { (203, 0), (203, 1), (203, 2), (203, 3), (203, 4), (203, 5),(203, 6), },            // [1][15][8][...]: Columns
                        new (int, int)[] { (206, 22), (206, 23), (206, 24), },            // [1][15][9][...]: Corpse piles
                        new (int, int)[] { (206, 0), (206, 1), (206, 3), (206, 4), (206, 5), (206, 6), },            // [1][15][10][...]: Skulls
                        new (int, int)[] { (300, 0), (300, 1), (300, 2), (300, 3), (300, 4), (300, 5), },            // [1][15][11][...]: Stalactites
                        new (int, int)[] { (300, 6), (300, 7), (300, 8), (300, 9), (300, 10), (300, 11), (300, 12), (300, 13), (300, 14), (300, 15), },            // [1][15][12][...]: Stalagmites
                        new (int, int)[] { (211, 18), (211, 19), },                // [1][15][13][...]: Stocks
                        new (int, int)[] { (206, 33), (206, 34), },            // [1][15][14][...]: Blood
                    },
                    new (int, int)[][] {            // [1][16][...][...]: Corpses
                        new (int, int)[] { (96, 4), (380, 1), },            // [1][16][0]: Human
                        new (int, int)[] { (401, 0), (401, 1), (401, 2), (401, 3), (401, 4), (401, 5), },            // [1][16][1][...]: Animals
                        new (int, int)[] { (305, 0), (305, 1), (305, 2), },            // [1][16][2][...]: Aquatic Monsters
                        new (int, int)[] { (405, 0), (405, 1), (405, 2), (405, 3), },            // [1][16][3][...]: Atronachs
                        new (int, int)[] { (400, 1), (400, 2), (400, 3), (400, 4), (400, 5), (400, 6), },            // [1][16][4][...]: Daedra
                        new (int, int)[] { (406, 0), (406, 1), (406, 2), (406, 3), (406, 4), (406, 5), },            // [1][16][5][...]: Diurnal Monsters
                        new (int, int)[] { (96, 0), (96, 1), (96, 2), (96, 5), },            // [1][16][6][...]: Shadow Monsters
                        new (int, int)[] { (306, 0), (306, 1), (306, 2), (306, 3), (306, 4), (306, 5), },            // [1][16][7][...]: Undead
                    },
                    new (int, int)[][] {            // [1][17][...][...]: Turned-off light sources
                        new (int, int)[] { (30210, 0), (30210, 1), (30210, 6), (30210, 14), (30210, 15), (30210, 19), (30210, 20), (30210, 21), (20101, 10), },            // [1][14][0][...]: Ground
                        new (int, int)[] { (30210, 2), (30210, 3), (30210, 4), (30210, 5), },            // [1][14][1][...]: Table/Shelf
                        new (int, int)[] {},            // [1][14][2][...]: Both
                        new (int, int)[] { (30210, 7), (30210, 9), (30210, 10), (30210, 23), },            // [1][14][3][...]: Hanging lights - big
                        new (int, int)[] { (218, 5), (30210, 8), (30210, 11), (30210, 12), (30210, 13), (30210, 22), (30210, 26), (30210, 27), },            // [1][14][4][...]: Hanging lights - small
                        new (int, int)[] { (30210, 24), (30210, 25), },            // [1][14][5][...]: Hanging lights - long
                        new (int, int)[] { (20100, 0), (20010, 2), (20100, 4), (20100, 6), (20100, 10), (20100, 11), },    // [1][14][6][...]: Hanging lights - fancy 
                        new (int, int)[] { (30210, 16), (30210, 17), (30210, 18), },            // [1][14][7][...]: Walled lights
                        new (int, int)[] { (30210, 28), (30210, 29), },            // [1][14][8][...]: Street lamps  
                    }
                },
                new (int, int)[][][] {          // [2][...][...][...]: Animals
                    new (int, int)[][] {            // [2][0][...][...]: High Rock
                        new (int, int)[] { (201, 7), (201, 8), (56790, 27), },            // [2][0][0][...]: Cats
                        new (int, int)[] { (201, 9), (201, 10), (56790, 28) },              // [2][0][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][0][2][...]: Horses
                        new (int, int)[] { (201, 3), (201, 4), },            // [2][0][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][0][4][...]: Pigs
                        new (int, int)[] { (10010, 3), (10010, 4), (10010, 5), (10010, 6), (10010, 7), (10010, 21), (10010, 22), (10010, 23), (10010, 24), (10010, 25), },        // [2][0][5][...]: Chicken
                        new (int, int)[] { (10010, 15), (10010, 16), (10010, 17), },            // [2][0][6][...]: Small Hoofed Livestock
                        new (int, int)[] { (10009, 7), (10009, 8), (10009, 19), (10009, 20), (10009, 21), (10009, 22), (10009, 23), },            // [2][0][7][...]: Wild - Large hooved
                        new (int, int)[] { (10009, 9), (10009, 10), (10009, 18), },            // [2][0][8][...]: Insects
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][0][9][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][0][10][...]: Domestics - Village vermin - Rock Doves
                        new (int, int)[] { (10010, 100), (10010, 101), (10010, 102), (10010, 103), (10010, 104), (10010, 105), (10010, 106), (10010, 107), (10010, 108), (10010, 109), (10010, 110), (10010, 111), (10010, 112), (10010, 113), (10010, 114), (10010, 115), (10010, 116), (10010, 117), (10010, 118), (10010, 119), (10010, 120), (10010, 121), (10010, 122), (10010, 123), (10010, 124), (10010, 125), (10010, 126), },    // [2][0][11][...]: Domestics - Waterfowl
                    },
                    new (int, int)[][] {            // [2][1][...][...]: Hammerfell
                        new (int, int)[] { (201, 7), (201, 8), (56790, 27), },               // [2][1][0][...]: Cats
                        new (int, int)[] { (201, 9), (201, 10), (56790, 28) },              // [2][1][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][1][2][...]: Horses
                        new (int, int)[] { (201, 2), (10010, 53), (10010, 54), (10010, 55), (10010, 56), (10010, 141), },                         // [2][1][3][...]: Camels
                        new (int, int)[] {},            // [2][1][4][...]: Bovines
                        new (int, int)[] { (10010, 8), (10010, 9), (10010, 10), (10010, 11), (10010, 12), (10010, 13), (10010, 14), },            // [2][1][5][...]: Chicken
                        new (int, int)[] { (10009, 5), (10009, 6), },           // [2][1][6][...]: Wild - Small Monsters
                        new (int, int)[] { (10009, 26), (10009, 27), (10009, 28), },            // [2][1][7][...]: Wild - Canids
                        new (int, int)[] { (10009, 11), (10009, 12), (10009, 13), (10009, 14), (10009, 15), (10009, 16), (10009, 17), },            // [2][1][8][...]: Monkeys
                        new (int, int)[] { (10010, 57), (10010, 136), (10010, 137), (10010, 138), (10010, 139), (10010, 140), },            // [2][1][9][...]: Riding and war camels
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][1][10][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][1][11][...]: Domestics - Village vermin - Rock Doves
                        new (int, int)[] { (10010, 127), (10010, 128), (10010, 129), (10010, 130), (10010, 131), (10010, 132), (10010, 133), (10010, 134), (10010, 135), },            // [2][1][12][...]: Domestics - Village vermin - Jungle Doves
                    },
                    new (int, int)[][] {            // [2][2][...][...]: Skyrim
                        new (int, int)[] { (201, 7), (201, 8), (56790, 27), },            // [2][2][0][...]: Cats
                        new (int, int)[] { (201, 9), (201, 10), (56790, 28) },              // [2][2][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][2][2][...]: Horses
                        new (int, int)[] { (201, 3), (201, 4), },            // [2][2][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][2][4][...]: Pigs
                        new (int, int)[] { (10010, 15), (10010, 16), (10010, 17), },            // [2][2][5][...]: Small Hoofed Livestock
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][2][6][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][2][7][...]: Domestics - Village vermin - Rock Doves
                    },
                    new (int, int)[][] {            // [2][3][...][...]: Morrowind
                        new (int, int)[] { (201, 7), (201, 8), (56790, 27), },            // [2][3][0][...]: Cats
                        new (int, int)[] { (201, 9), (201, 10), (56790, 28) },              // [2][3][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][3][2][...]: Horses
                        new (int, int)[] { (201, 3), (201, 4), },            // [2][3][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][3][4][...]: Pigs
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][3][5][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][3][6][...]: Domestics - Village vermin - Rock Doves
                    },
                    new (int, int)[][] {            // [2][4][...][...]: Sumurset
                        new (int, int)[] { (201, 7), (201, 8), (56790, 27), },            // [2][4][0][...]: Cats
                        new (int, int)[] { (201, 9), (201, 10), (56790, 28) },              // [2][4][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][4][2][...]: Horses
                        new (int, int)[] { (201, 3), (201, 4), },            // [2][4][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][4][4][...]: Pigs
                        new (int, int)[] { (10010, 15), (10010, 16), (10010, 17), },            // [2][2][5][...]: Small Hoofed Livestock
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][4][6][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][4][7][...]: Domestics - Village vermin - Rock Doves
                    },
                    new (int, int)[][] {            // [2][5][...][...]: Valenwood
                        new (int, int)[] { (201, 7), (201, 8), (56790, 27), },            // [2][5][0][...]: Cats
                        new (int, int)[] { (201, 9), (201, 10), (56790, 28) },              // [2][5][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][5][2][...]: Horses
                        new (int, int)[] { (201, 3), (201, 4), },            // [2][5][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][5][4][...]: Pigs
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][5][5][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][5][6][...]: Domestics - Village vermin - Rock Doves
                    },
                    new (int, int)[][] {            // [2][6][...][...]: Elsweyr
                        new (int, int)[] {},            // [2][6][0][...]: Cats
                        new (int, int)[] {},              // [2][6][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][6][2][...]: Horses
                        new (int, int)[] { (201, 3), (201, 4), },            // [2][6][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][6][4][...]: Pigs
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][6][5][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][6][6][...]: Domestics - Village vermin - Rock Doves
                    },
                    new (int, int)[][] {            // [2][7][...][...]: Black Marsh
                        new (int, int)[] {},            // [2][7][0][...]: Cats
                        new (int, int)[] {},              // [2][7][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][7][2][...]: Horses
                        new (int, int)[] {},            // [2][7][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][7][4][...]: Pigs
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][7][5][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][7][6][...]: Domestics - Village vermin - Rock Doves
                    },
                    new (int, int)[][] {            // [2][8][...][...]: Cyrodiil
                        new (int, int)[] { (201, 7), (201, 8), (56790, 27), },            // [2][0][0][...]: Cats
                        new (int, int)[] { (201, 9), (201, 10), (56790, 28) },              // [2][0][1][...]: Dogs
                        new (int, int)[] { (201, 0), (201, 1), },               // [2][0][2][...]: Horses
                        new (int, int)[] { (201, 3), (201, 4), },            // [2][0][3][...]: Bovines
                        new (int, int)[] { (201, 5), (201, 6), },               // [2][0][4][...]: Pigs
                        new (int, int)[] { (10010, 15), (10010, 16), (10010, 17), },            // [2][2][5][...]: Small Hoofed Livestock
                        new (int, int)[] { (10010, 33), (10010, 36), (10010, 37), (10010, 38), (10010, 39), (10010, 40), (10010, 41), },            // [2][8][6][...]: Domestics - Village vermin - Rats
                        new (int, int)[] { (10010, 42), (10010, 43), (10010, 44), (10010, 45), (10010, 46), (10010, 47), (10010, 48), (10010, 49), (10010, 50), },            // [2][8][7][...]: Domestics - Village vermin - Rock Doves
                    },
                    new (int, int)[][] {            // [2][9][...][...]: Alik'r Desert
                        new (int, int)[] {},            // [2][9][0][...]: Wild - Small hooved
                        new (int, int)[] { (10009, 24), (10009, 25), },            // [2][9][1][...]: Wild - Large Monster
                        new (int, int)[] {},            // [2][9][2][...]: Wild - Avian
                    },
                    new (int, int)[][] {            // [2][10][...][...]: Dragontail Mountains
                        new (int, int)[] { (10009, 0), (10009, 3), },            // [2][10][0][...]: Wild Avian
                    },
                    new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, 
                    new (int, int)[][] {            // [2][25][...][...]: Wrothgarian Mountains
                        new (int, int)[] { (10010, 90), (10010, 91), (10010, 92), (10010, 93), (10010, 94), (10010, 95), (10010, 96), (10010, 97), (10010, 98), },            // [2][25][0][...]: Domestics - Cattle
                        new (int, int)[] { (10009, 4), },            // [2][25][1][...]: Wild - Small hooved
                        new (int, int)[] { (10009, 0), (10009, 1), (10009, 2), (10009, 3), },            // [1][25][2][...]: Wild - Avian
                    },
                    new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, 
                    new (int, int)[][] {            // [2][32][...][...]: Wayrest
                        new (int, int)[] { (10010, 26), (10010, 27), (10010, 28), (10010, 29), (10010, 30), (10010, 31), },            // [2][32][0][...]: Domestics - Horses
                        new (int, int)[] {},            // [2][32][1][...]: Wild - Small hooved
                        new (int, int)[] {},            // [2][32][2][...]: Wild - Large Monster
                        new (int, int)[] {},            // [2][32][3][...]: Wild - Avian
                    },
                    new (int, int)[][] {}, new (int, int)[][] {}, 
                    new (int, int)[][] {            // [2][35][...][...]: Orsinium Area
                        new (int, int)[] { (10010, 34), (10010, 35), },            // [2][35][0][...]: Orcish Tame Boar
                        new (int, int)[] {},            // [2][35][1][...]: Wild - Small hooved
                        new (int, int)[] {},            // [2][35][2][...]: Wild - Large Monster
                        new (int, int)[] {},            // [2][35][3][...]: Wild - Avian
                    },
                    new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, 
                    new (int, int)[][] {            // [2][41][...][...]: Northmoor
                        new (int, int)[] { (10010, 81), (10010, 82), (10010, 83), (10010, 84), (10010, 85), (10010, 86), (10010, 87), (10010, 88), (10010, 89), },            // [2][41][0][...]: Domestics - Cattle
                    },
                    new (int, int)[][] {}, 
                    new (int, int)[][] {            // [2][43][...][...]: Alcaire
                        new (int, int)[] { (10010, 2), (10010, 32), },            // [2][43][0][...]: Domestics - Horses
                        new (int, int)[] { (10010, 60), (10010, 62), (10010, 63), (10010, 64), (10010, 65), (10010, 66), (10010, 67), (10010, 68), (10010, 69), (10010, 70), (10010, 71), (10010, 72), },            // [2][43][1][...]: Domestics - Cattle
                        new (int, int)[] {},            // [2][43][2][...]: Wild - Small hooved
                        new (int, int)[] {},            // [2][43][3][...]: Wild - Large Monster
                        new (int, int)[] {},            // [2][43][4][...]: Wild - Avian
                    },
                    new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, 
                    new (int, int)[][] {            // [2][50][...][...]: Daenia
                        new (int, int)[] { (10010, 73), (10010, 74), (10010, 75), (10010, 76), (10010, 77), (10010, 78), },            // [2][50][0][...]: Domestics - Pets
                    },
                    new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, new (int, int)[][] {}, 
                    new (int, int)[][] {            // [2][68][...][...]: Glenumbra Moors
                        new (int, int)[] { (10010, 0), },            // [2][68][0][...]: Domestics - Horses
                        new (int, int)[] {},            // [2][68][1][...]: Wild - Small hooved
                        new (int, int)[] {},            // [2][68][2][...]: Wild - Large Monster
                        new (int, int)[] {},            // [2][68][3][...]: Wild - Avian
                    },
                    new (int, int)[][] {            // [2][X][...][...]: Iliac Bay
                        new (int, int)[] {},            // [2][X][0][...]: Domestics - Horses
                        new (int, int)[] { (10010, 18), (10010, 19), (10010, 20), (10010, 61), (10010, 80), (10010, 99), },            // [2][X][1][...]: Domestics - Cattle
                        new (int, int)[] {},            // [2][X][2][...]: Wild - Small hooved
                        new (int, int)[] {},            // [2][X][3][...]: Wild - Large Monster
                        new (int, int)[] { (10010, 51), (10010, 52), },            // [2][X][4][...]: Wild Avian
                    },
                    new (int, int)[][] {            // [2][X][...][...]: Coast
                        new (int, int)[] {},            // [2][X][0][...]: Domestics - Horses
                        new (int, int)[] {},            // [2][X][1][...]: Wild - Small hooved
                        new (int, int)[] {},            // [2][X][2][...]: Wild - Large Monster
                        new (int, int)[] { (201, 11), (10009, 3), },    // [2][X][3][...]: Wild Avian
                    },
                    new (int, int)[][] {            // [2][Y][...][...]: Ocean
                        new (int, int)[] { (10009, 29), (10009, 30), (10009, 31), },            // [2][Y][0][...]: Dolphins 
                    },
                    new (int, int)[][] {            // [2][Z][...][...]: Captivity
                        new (int, int)[] { (10010, 1), },            // [2][Z][0][...]: Pet - Exotic
                        new (int, int)[] { (10010, 79), },            // [2][Z][1][...]: Captive - Arena
                    }
                },
                new (int, int)[][][] {          // [3][...][...][...]: Misc Exterior stuff (usually not too randomisable)
                    new (int, int)[][] {            // [3][0][...][...]: Countryside Stuff
                        new (int, int)[] { (212, 1), },            // [3][0][0][...]: Hay stack
                        new (int, int)[] { (253, 21), },            // [3][0][1][...]: Manure
                        new (int, int)[] { (213, 11), (213, 12), (10023, 0), (56790, 15), },            // [3][0][2][...]: Dead wood (second one is deader) and other similar clutter
                        new (int, int)[] { (212, 15), (212, 16), },            // [3][0][3][...]: Hay ricks
                        new (int, int)[] { (198, 4), (213, 15), (213, 16), (213, 17), },        // [3][0][4][...]: Shrubs
                        new (int, int)[] { (212, 17), (212, 18), },        // [3][0][5][...]: Standing stones
                        new (int, int)[] { (206, 19), (206, 20), (206, 21), },            // [3][0][6][...]: Tombstones
                        new (int, int)[] { (105, 0), (105, 1), (105, 2), (105, 3), (105, 4), (105, 5), (105, 6), (105, 7), (105, 8), (105, 9), (105, 10), (106, 0), (106, 1), (106, 2), (106, 3), (106, 4), (106, 5), (106, 6), },            // [3][0][7][...]: Underwater
                        new (int, int)[] { (10008, 0), (10008, 1), (10008, 2), (10008, 3), },    // [3][0][8][...]: Animal corpses
                        new (int, int)[] { (10022, 0), (10022, 1), (10022, 2), (10022, 3), },            // [3][0][9][...]: Cooking Firepit
                        new (int, int)[] { (10026, 0), (10026, 1), },            // [3][0][10][...]: Nests
                        new (int, int)[] { (10027, 5), },            // [3][0][11][...]: Hose
                        new (int, int)[] { (10023, 1), }            // [3][0][12][...]: Grape Harvest Tub
                    },
                    new (int, int)[][] {            // [3][1][...][...]: Town Stuff
                        new (int, int)[] { (212, 0), },             // [3][1][0][...]: Well
                        new (int, int)[] { (212, 11), (212, 12), }, // [3][1][1][...]: Wood Pile
                        new (int, int)[] { (212, 2), (212, 3), },            // [3][1][2][...]: Fountain (second one is dry)
                        new (int, int)[] { (212, 4), (212, 5), (212, 6), },        // [3][1][3][...]: Signposts
                        new (int, int)[] { (211, 15), (211, 16), (211, 17) },        // [3][1][4][...]: Wagon wheels
                        new (int, int)[] { (212, 8), (212, 9), },    // [3][1][5][...]: Well pumps
                        new (int, int)[] { (212, 10), },            // [3][1][6][...]: Sundial
                        new (int, int)[] { (205, 27), (205, 28), },            // [3][1][7][...]: Wheelbarrows
                        new (int, int)[] { (212, 13), (212, 14), },            // [3][1][8][...]: Wood posts
                        new (int, int)[] { (10025, 0), },            // [3][1][9][...]: Broken bottle
                        new (int, int)[] { (10025, 1),  },            // [3][1][10][...]: Add
                        new (int, int)[] { (10028, 0), (10028, 1), (10028, 2), (10028, 3), },            // [3][1][11][...]: Exterior statues
                        new (int, int)[] { (53, 0), (53, 2), (53, 6), (53, 7), (53, 8), (53, 9), (53, 10), (53, 12), (53, 14), (53, 17), (53, 18), (53, 19), (53, 20), (53, 21), (53, 23), (53, 24), (53, 25), (53, 26), (53, 28), (53, 29), (53, 30), (53, 31), },        // [3][1][12][...]:     Billboard store-signs
                    }
                },
                new (int, int)[][][] {          // [4][...][...][...]: Plants and other stuff
                    new (int, int)[][] {            // [4][0][...][...]: Crops
                        new (int, int)[] { (301, 0), (301, 1), (301, 6), (10024, 0), },            // [4][0][0][...]: Wheat?
                        new (int, int)[] { (301, 2), (301, 7), (301, 8), (301, 9), },          // [4][0][1][...]: Tall, slim green
                        new (int, int)[] { (301, 3), (301, 4), },            // [4][0][2][...]: Sunflower
                        new (int, int)[] { (301, 5), (301, 20), },            // [4][0][3][...]: Red berry bush
                        new (int, int)[] { (301, 10), },            // [4][0][4][...]: Potatoes
                        new (int, int)[] { (301, 11), },            // [4][0][5][...]: Tomatoes?
                        new (int, int)[] { (301, 12), },            // [4][0][6][...]: Aubergine?
                        new (int, int)[] { (301, 13), },            // [4][0][7][...]: Unidentified white-flowered something
                        new (int, int)[] { (301, 14), },            // [4][0][8][...]: Chili Peppers
                        new (int, int)[] { (301, 15), },            // [4][0][9][...]: Unidentified blue-flowered something
                        new (int, int)[] { (301, 16), },            // [4][0][10][...]: Unidentified yellow-flowered something
                        new (int, int)[] { (301, 17), },            // [4][0][11][...]: Unidentified white/purple-flowered something
                        new (int, int)[] { (301, 18), },            // [4][0][12][...]: Cabbage
                        new (int, int)[] { (301, 19), (301, 21), },            // [4][0][13][...]: Something yellow, tall and bushy
                        new (int, int)[] { (301, 22), },            // [4][0][14][...]: White-flowered bush
                        new (int, int)[] { (301, 23), },            // [4][0][15][...]: Blue-flowered bush
                        new (int, int)[] { (10024, 1), },            // [4][0][16][...]: Grain
                    },
                    new (int, int)[][] {        // [4][1][...][...]: Plants
                        new (int, int)[] { (503, 1), (503, 7), (503, 8), (503, 9), (503, 10), (503, 14), (503, 15), (503, 16), (503, 17), (503, 23), (503, 24), (503, 25), (503, 26), (503, 27), (503, 29), (503, 31), },        // [4][1][0][...]: Desert
                        new (int, int)[] { (508, 2), (508, 7), (508, 8), (508, 9), (508, 11), (508, 14), (508, 21), (508, 22), (508, 23), (508, 26), (508, 27), (508, 28), (508, 29), },        // [4][1][1][...]: Haunted Woodlands
                        new (int, int)[] { (510, 2), (510, 7), (510, 8), (510, 9), (510, 10), (510, 21), (510, 22), (510, 23), (510, 26), (510, 29), },        // [4][1][2][...]: Mountain
                        new (int, int)[] { (500, 1), (500, 2), (500, 5), (500, 6), (500, 7), (500, 8), (500, 9), (500, 10), (500, 11), (500, 20), (500, 21), (500, 22), (500, 23), (500, 24), (500, 26), (500, 27), (500, 29), (500, 31), },        // [4][1][3][...]: Rain Forest
                        new (int, int)[] { (5, 7), (5, 8), (5, 9), (5, 10), (5, 17), (5, 23), (5, 24), (5, 25), (5, 26), (5, 27), (5, 29), (5, 31), },        // [4][1][4][...]: Tropical Savannah
                        new (int, int)[] { (501, 1), (501, 2), (501, 7), (501, 8), (501, 9), (501, 14), (501, 18), (501, 20), (501, 21), (501, 22), (501, 25), (501, 26), (501, 27), (501, 28), (501, 29), (501, 31), },        // [4][1][5][...]: Subtropical
                        new (int, int)[] { (502, 1), (502, 7), (502, 8), (502, 9), (502, 11), (502, 14), (502, 20), (502, 21), (502, 22), (502, 23), (502, 26), (502, 27), (502, 28), (502, 29), (502, 31), },        // [4][1][6][...]: Swamp
                        new (int, int)[] { (504, 1), (504, 2), (504, 7), (504, 8), (504, 9), (504, 10), (504, 21), (504, 22), (504, 23), (504, 24), (504, 26), (504, 27), (504, 28), (504, 29), (504, 31), },        // [4][1][7][...]: Woodland
                        new (int, int)[] { (506, 2), (506, 7), (506, 8), (506, 9), (506, 21), (506, 22), (506, 23), (506, 26), (506, 27), (506, 29), (506, 31), },        // [4][1][8][...]: Woodland Hills
                        new (int, int)[] { (10030, 1), (10030, 2), (10030, 7), (10030, 8), (10030, 9), (10030, 10), (10030, 17), (10030, 18), (10030, 20), (10030, 21), (10030, 22), (10030, 25), (10030, 26), (10030, 28), (10030, 29), },        // [4][1][9][...]: Maquis
                    },
                    new (int, int)[][] {        // [4][2][...][...]: Rocks
                        new (int, int)[] { (503, 2), (503, 3), (503, 4), (503, 6), (503, 18), (503, 19), (503, 20), (503, 21), (503, 22), },        // [4][2][0][...]: Desert
                        new (int, int)[] { (508, 1), (508, 3), (508, 4), (508, 5), (508, 6), (508, 10), (508, 12), (508, 17), },        // [4][2][1][...]: Haunted Woodlands
                        new (int, int)[] { (510, 1), (510, 3), (510, 4), (510, 6), (510, 14), (510, 17), (510, 18), (510, 27), (510, 28), (510, 31), },        // [4][2][2][...]: Mountains
                        new (int, int)[] { (500, 4), (500, 17), (500, 19), (500, 28), },        // [4][2][3][...]: Rain Forest
                        new (int, int)[] { (5, 1), (5, 2), (5, 3), (5, 4), (5, 6), (5, 18), (5, 19), (5, 20), (5, 21), (5, 22), },        // [4][2][4][...]: Tropical Savannah
                        new (int, int)[] { (501, 3), (501, 4), (501, 5), (501, 6), (501, 10), (501, 23), },        // [4][2][5][...]: Subtropical
                        new (int, int)[] { (502, 2), (502, 3), (502, 4), (502, 5), (502, 6), (502, 10), },        // [4][2][6][...]: Swamp
                        new (int, int)[] { (504, 3), (504, 4), (504, 5), (504, 6), },        // [4][2][7][...]: Woodland
                        new (int, int)[] { (506, 1), (506, 3), (506, 4), (506, 6), (506, 17), (506, 18), (506, 28), },        // [4][2][8][...]: Woodland Hills
                        new (int, int)[] { (10030, 0), (10030, 3), (10030, 4), (10030, 5), (10030, 6), (10030, 23), },        // [4][2][9][...]: Maquis
                    },
                    new (int, int)[][] {        // [4][3][...][...]: Trees
                        new (int, int)[] { (503, 5), (503, 11), (503, 12), (503, 13), (503, 28), (503, 30), },        // [4][3][0][...]: Desert
                        new (int, int)[] { (508, 13), (508, 15), (508, 16), (508, 18), (508, 19), (508, 20), (508, 24), (508, 25), (508, 30), (508, 31), },        // [4][3][1][...]: Haunted Woodland
                        new (int, int)[] { (510, 5), (510, 11), (510, 12), (510, 13), (510, 15), (510, 16), (510, 19), (510, 20), (510, 24), (510, 25), (510, 30), },        // [4][3][2][...]: Mountains
                        new (int, int)[] { (500, 3), (500, 12), (500, 13), (500, 14), (500, 15), (500, 16), (500, 18), (500, 25), (500, 30), },        // [4][3][3][...]: Rain Forest
                        new (int, int)[] { (5, 5), (5, 11), (5, 12), (5, 13), (5, 14), (5, 15), (5, 16), (5, 28), (5, 30), },        // [4][3][4][...]: Tropical Savannah
                        new (int, int)[] { (501, 11), (501, 12), (501, 13), (501, 15), (501, 16), (501, 17), (501, 19), (501, 24), (501, 30), },        // [4][3][5][...]: Subtropical
                        new (int, int)[] { (502, 12), (502, 13), (502, 15), (502, 16), (502, 17), (502, 18), (502, 19), (502, 24), (502, 25), (502, 30), },        // [4][3][6][...]: Swamp
                        new (int, int)[] { (504, 11), (504, 12), (504, 13), (504, 14), (504, 15), (504, 16), (504, 17), (504, 18), (504, 19), (504, 20), (504, 25), (504, 30), },        // [4][3][7][...]: Woodland
                        new (int, int)[] { (506, 5), (506, 10), (506, 11), (506, 12), (506, 13), (506, 14), (506, 15), (506, 16), (506, 19), (506, 20), (506, 24), (506, 25), (506, 30), },        // [4][3][8][...]: Woodland Hills
                        new (int, int)[] { (10030, 11), (10030, 12), (10030, 13), (10030, 14), (10030, 15), (10030, 16), (10030, 19), (10030, 24), (10030, 27), (10030, 30), (10030, 31), },        // [4][3][9][...]: Maquis
                    },
                    new (int, int)[][] {    // [4][4][...][...]: Seasonal Crops - EXPERIMENTAL (every entry is ordered as follows: 0 = spring, 1 = summer, 2 = autumn, 3 = winter)
                        new (int, int)[] { (10035, 11), (10036, 11), (10037, 11), (10038, 11), },      // [4][4][0][...]: Green Berry Bush
                        new (int, int)[] { (10035, 7), (10036, 7), (10037, 7), (10038, 7), },    // [4][4][1][...]: White Poppy
                        new (int, int)[] { (10035, 6), (10036, 6), (10037, 6), (10038, 6), },    // [4][4][2][...]: Red Poppy
                        new (int, int)[] { (10035, 4), (10036, 4), (10037, 4), (10038, 4), },    // [4][4][3][...]: White Grapevine
                        new (int, int)[] { (10035, 5), (10036, 5), (10037, 5), (10038, 5), },    // [4][4][4][...]: Golden Poppy
                        new (int, int)[] { (10035, 3), (10036, 3), (10037, 3), (10038, 3), },    // [4][4][5][...]: Grapevine
                        new (int, int)[] { (10035, 2), (10036, 2), (10037, 2), (10038, 2), },    // [4][4][6][...]: Tomato
                        new (int, int)[] { (10035, 1), (10036, 1), (10037, 1), (10038, 1), },    // [4][4][7][...]: Cabbage
                        new (int, int)[] { (10035, 0), (10036, 0), (10037, 0), (10038, 0), },    // [4][4][8][...]: Wheat
                        new (int, int)[] { (10035, 10), (10036, 10), (10037, 10), (10038, 10), },    // [4][4][9][...]: Yellow Berry Bush
                        new (int, int)[] { (10035, 9), (10036, 9), (10037, 9), (10038, 9), },    // [4][4][10][...]: Red Berry Bush
                        new (int, int)[] { (10035, 8), (10036, 8), (10037, 8), (10038, 8), },    // [4][4][11][...]: Black Poppy                
                    },
                    new (int, int)[][] {    // [4][5][...][...]: Seasonal Trees - EXPERIMENTAL
                        new (int, int)[] { (10061, 0), (10061, 1), (10061, 2), },    // [4][5][0][...]: Woodland Spring
                        new (int, int)[] { (10062, 0), (10062, 1), (10062, 2), },    // [4][5][0][...]: Woodland Summer
                        new (int, int)[] { (10063, 0), (10063, 1), (10063, 2), },    // [4][5][0][...]: Woodland Autumn
                        new (int, int)[] { (10060, 0), (10060, 1), (10060, 2), },    // [4][5][0][...]: Woodland Winter
                        new (int, int)[] { (10044, 0), (10044, 1), (10044, 2), },    // [4][5][4][...]: Woodland Harvested (not sure what these were meant for...)
                    }
                }
            };

            return billboardType;
        }
    }
}