using UnityEngine;
using UnityEngine.UI;

public class ResourceHud : MonoBehaviour
{
    public Text label;
    int stoneCount;
    int oreCount;

    void Start()
    {
        Refresh();
    }

    public void Add(BlockKind kind)
    {
        if (kind == BlockKind.Ore)
            oreCount++;
        else
            stoneCount++;

        Refresh();
    }

    public void Refresh()
    {
        if (label != null)
            label.text = "Stein: " + stoneCount + "\nErz: " + oreCount;
    }
}
