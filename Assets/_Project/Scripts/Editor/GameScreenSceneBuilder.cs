using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace TLOW.EditorTools
{
    /// <summary>Menu TLOW → Build Game Screen Scene: creates Scenes/GameScreen.unity with the desk UI.</summary>
    public static class GameScreenSceneBuilder
    {
        const string Art = "Assets/_Project/Art/GameScene/";
        const string ScenePath = "Assets/_Project/Scenes/GameScreen.unity";
        const string CursedSdf = "Assets/_Project/Fonts/Cursedfont-Regular SDF.asset";
        const string HandTtf = "Assets/ThirdParty/Fonts/KaushanScript/KaushanScript-Regular.ttf";
        const string HandSdf = "Assets/ThirdParty/Fonts/KaushanScript/KaushanScript-Regular SDF.asset";
        const string WordsPath = "Assets/_Project/Data/words.json";

        [MenuItem("TLOW/Build Game Screen Scene")]
        public static void BuildScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureSingleSprite(Art + "bg_wood.png");
            var hand = EnsureFontAsset(HandTtf, HandSdf);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.2f, 0.1f, 0.1f);
            }
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var go = new GameObject("GameScreen");
            var gs = go.AddComponent<GameScreen>();
            gs.bgWood = Largest(Art + "bg_wood.png");
            gs.carpet = Largest(Art + "tabletop_carpet.png");
            gs.carpetBit = SecondLargest(Art + "tabletop_carpet.png");
            gs.notes = Largest(Art + "notes.png");
            gs.taskPaper = Largest(Art + "task_paper.png");
            gs.cursedPaper = Largest(Art + "cursed_paper.png");
            gs.lifeIcon = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            gs.cursedFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CursedSdf);
            gs.handFont = hand;
            gs.wordsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(WordsPath);

            if (gs.cursedFont == null) Debug.LogWarning("[TLOW] Cursed font asset not found at " + CursedSdf);
            if (gs.wordsJson == null) Debug.LogWarning("[TLOW] words.json not found at " + WordsPath);

            gs.Build();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            Selection.activeGameObject = go;
            Debug.Log("[TLOW] GameScreen scene built: " + ScenePath + ". Press Play.");
        }

        [MenuItem("TLOW/Rebuild Game Screen UI")]
        public static void RebuildUI()
        {
            var gs = Object.FindFirstObjectByType<GameScreen>();
            if (gs == null) { Debug.LogWarning("[TLOW] No GameScreen in the open scene."); return; }
            gs.Build();
            EditorSceneManager.MarkSceneDirty(gs.gameObject.scene);
        }

        static Sprite[] SpritesAt(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
                .OrderByDescending(s => s.rect.width * s.rect.height).ToArray();

        static Sprite Largest(string path)
        {
            var s = SpritesAt(path);
            if (s.Length == 0) Debug.LogWarning("[TLOW] No sprite in " + path);
            return s.Length > 0 ? s[0] : null;
        }

        static Sprite SecondLargest(string path)
        {
            var s = SpritesAt(path);
            return s.Length > 1 ? s[1] : null;
        }

        static void EnsureSingleSprite(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            if (ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.SaveAndReimport();
            }
        }

        static TMP_FontAsset EnsureFontAsset(string ttfPath, string sdfPath)
        {
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(sdfPath);
            if (fa != null) return fa;

            var font = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (font == null)
            {
                Debug.LogWarning("[TLOW] Font not found: " + ttfPath + " (TMP default font will be used)");
                return null;
            }

            fa = TMP_FontAsset.CreateFontAsset(font);
            fa.name = Path.GetFileNameWithoutExtension(sdfPath);
            AssetDatabase.CreateAsset(fa, sdfPath);
            if (fa.material != null)
            {
                fa.material.name = fa.name + " Material";
                AssetDatabase.AddObjectToAsset(fa.material, fa);
            }
            if (fa.atlasTextures != null)
            {
                foreach (var tex in fa.atlasTextures)
                {
                    if (tex == null) continue;
                    tex.name = fa.name + " Atlas";
                    AssetDatabase.AddObjectToAsset(tex, fa);
                }
            }
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            return fa;
        }

        static void AddToBuildSettings(string path)
        {
            var list = EditorBuildSettings.scenes.ToList();
            if (list.Any(s => s.path == path)) return;
            list.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
