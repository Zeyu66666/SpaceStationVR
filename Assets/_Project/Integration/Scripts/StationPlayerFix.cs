using UnityEngine;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 玩家实测问题的运行期源头修正：清掉气闸舱漂浮杂物、把培养盒幼苗收回罩内、
    /// 把走廊柑橘收纳到餐桌防飘。全部按对象名幂等执行，不依赖场景序列化引用。
    /// </summary>
    public static class StationPlayerFix
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Apply()
        {
            RemoveAirlockClutter();
            FitPlantBoxSeedlings();
            StowCitrus();
            OpenCupolaSideCovers();


        }

        static void OpenCupolaSideCovers()
        {
            // Cupola_SideFrame_R/L 是遮住侧屏的实心盖板；侧屏 Cupola_SideGlass_R/L
            // 本身是正常工作的主屏遥测。隐藏盖板即可，不新增几何/材质。
            foreach (var name in new[] { "Cupola_SideFrame_R", "Cupola_SideFrame_L" })
            {
                var go = GameObject.Find(name);
                if (go == null) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    if (r != null) r.enabled = false;
            }
        }
        static void StowCitrus()
        {
            var citrus = GameObject.Find("Ambient_FloatingCitrus_Hab");
            if (citrus == null) return;
            var floatProp = citrus.GetComponent<StationAmbientZeroGProp>();
            if (floatProp != null) floatProp.enabled = false;
            citrus.transform.SetPositionAndRotation(
                new Vector3(-0.62f, -0.48f, 5.55f),
                Quaternion.Euler(0f, 28f, 0f));
        }

        static void RemoveAirlockClutter()
        {
            foreach (var name in new[] { "Ambient_CalibCube_NodeHub", "Ambient_Strap_NodeHub" })
            {
                var go = GameObject.Find(name);
                if (go != null) Object.Destroy(go);
            }
        }

        static void FitPlantBoxSeedlings()
        {
            var box = GameObject.Find("Prop_SpacePlantBox");
            if (box == null) return;
            var seedlings = box.transform.Find("PlantBox_Seedlings");
            if (seedlings == null) return;
            seedlings.localScale = Vector3.Scale(seedlings.localScale, new Vector3(0.76f, 0.74f, 0.76f));
            seedlings.localPosition += new Vector3(0f, -0.028f, 0f);
        }
    }
}






