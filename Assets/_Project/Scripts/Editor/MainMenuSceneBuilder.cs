using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace TLOW.EditorTools
{
    /// <summary>Menu TLOW → Build Main Menu Scene: creates Scenes/MainMenu.unity and puts it first in Build Settings.</summary>
    public static class MainMenuSceneBuilder
    {
        const string Art = "Assets/_Project/Art/GameScene/";
        const string ScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        const string GamePath = "Assets/_Project/Scenes/GameScreen.unity";
        const string FontTtf = "Assets/ThirdParty/Fonts/Lora/Lora-SemiBold.ttf";
        const string FontSdf = "Assets/ThirdParty/Fonts/Lora/Lora-SemiBold SDF.asset";

        [MenuItem("TLOW/Build Main Menu Scene")]
        public static void BuildScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
            }
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var menu = new GameObject("MainMenu").AddComponent<MainMenu>();
            menu.background = Single(Art + "bc_menu.png");
            menu.blurredIntro = Single(Art + "bc_menu_blured_intro.png");
            menu.hand = Single(Art + "bc_menu_hand.png");
            menu.buttons = Single(Art + "bc_menu_buttons.png");
            menu.font = EnsureFontAsset(FontTtf, FontSdf);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            // menu first, game second
            var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != GamePath).ToList();
            list.Insert(0, new EditorBuildSettingsScene(GamePath, true));
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();

            Selection.activeGameObject = menu.gameObject;
            Debug.Log("[TLOW] MainMenu scene built: " + ScenePath + ". Press Play.");
        }

        static TMP_FontAsset EnsureFontAsset(string ttfPath, string sdfPath)
        {
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(sdfPath);
            if (fa != null) return fa;
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (font == null) { Debug.LogWarning("[TLOW] Font not found: " + ttfPath); return null; }

            fa = TMP_FontAsset.CreateFontAsset(font);
            fa.name = System.IO.Path.GetFileNameWithoutExtension(sdfPath);
            AssetDatabase.CreateAsset(fa, sdfPath);
            if (fa.material != null) { fa.material.name = fa.name + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa); }
            if (fa.atlasTextures != null)
                foreach (var tex in fa.atlasTextures)
                    if (tex != null) { tex.name = fa.name + " Atlas"; AssetDatabase.AddObjectToAsset(tex, fa); }
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            return fa;
        }

        /// <summary>Makes the texture one full-size sprite (so 1920x1080 layers line up) and returns it.</summary>
        static Sprite Single(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogWarning("[TLOW] Not found: " + path); return null; }
            if (ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single || ti.npotScale != TextureImporterNPOTScale.None)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
