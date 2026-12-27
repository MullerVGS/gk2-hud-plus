// Mistura de ponta a ponta na mesa de alquimia aberta (alquimia-mesa.cs), só no green: escolhe os ingredientes pela janela
// dos baús com clique por raycast (pega algo cobrindo o botão) e aperta o botão de misturar. ACAO = "misturar" (confere que a
// mistura começou e que ingredientes e frascos foram gastos), "preparar" (escolhe e para antes do botão) ou "itens" (clica em
// cada item aceito e confere que ele entra na mesa). ONDE = "jogador", "bolsa" ou "bau": onde ficam os ingredientes do teste.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class Snippet
{
    const string ACAO = "misturar";
    const string ONDE = "jogador";
    const string Secao = "gk2crafting_available";

    static T Campo<T>(object o, Type t, string nome) => (T)AccessTools.Field(t, nome).GetValue(o);

    static string Clicar(GameObject alvo)
    {
        Vector2 c = Demo.Center(alvo.transform);
        var ev = new PointerEventData(EventSystem.current) { position = new Vector2(c.x, Screen.height - c.y), button = PointerEventData.InputButton.Left };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(ev, hits);
        if (hits.Count == 0) return "nada sob o cursor";
        GameObject h = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
        if (h == null || !(h.transform.IsChildOf(alvo.transform) || alvo.transform.IsChildOf(h.transform)))
            return "coberto por " + hits[0].gameObject.name + " (" + hits[0].gameObject.transform.root.name + ")";
        ExecuteEvents.Execute(h, ev, ExecuteEvents.pointerClickHandler);
        return null;
    }

    static IEnumerable<UIItemCell> Celulas(MultiInventoryWidget w) => w.DrawnInventories.Where(d => d.gameObject.activeSelf)
        .SelectMany(d => d.Cells).Where(c => c.DisplayingItem != null && !c.DisplayingItem.IsEmpty && c.IsInteractable);

    static void Mostrar(MultiInventoryWidget w, UIItemCell cell)
    {
        var sr = Campo<ScrollRect>(w, typeof(MultiInventoryWidget), "scrollRect");
        float sobra = sr.content.rect.height - sr.viewport.rect.height;
        if (sobra <= 0) return;
        Vector3 p = sr.content.InverseTransformPoint(cell.transform.position);
        float y = sr.content.rect.yMax - p.y - sr.viewport.rect.height / 2f;
        sr.verticalNormalizedPosition = 1f - Mathf.Clamp01(y / sobra);
        Canvas.ForceUpdateCanvases();
    }

    public static IEnumerator Run()
    {
        if (Application.productName != "GK2 Green Instance") throw new InvalidOperationException("exclusivo do green");
        var mesa = LazyUI.GetWindow<UIAlchemyWindow>();
        var escolha = LazyUI.GetWindow<UIMultiInventoryWindow>();
        if (!mesa.IsShown) { yield return "mesa fechada (rode alquimia-mesa.cs)"; yield break; }
        var ks = MainGame.Instance.GameSave.knowledgeSystem;
        var wgo = Campo<UIAlchemyWindowData>(mesa, typeof(LazyWindow<UIAlchemyWindowData>), "data").Wgo.Data;
        var ingredientes = Campo<List<UIAlchemyIngredient>>(mesa, typeof(UIAlchemyWindow), "ingredients").Where(i => i.gameObject.activeSelf).ToList();
        var widget = Campo<MultiInventoryWidget>(escolha, typeof(UIMultiInventoryWindow), "multiInventoryWidget");
        bool Pesquisado(string id) { var s = GameBalance.GetSurveyDefForItemOrNull(id); return s != null && ks.IsSurveyCompleted(s); }

        if (ACAO == "itens")
        {
            var falhas = new List<string>();
            int total = 0;
            for (int n = 0; ; n++)
            {
                string e0 = Clicar(ingredientes[0].cell.gameObject);
                if (e0 != null) { yield return "ingrediente: " + e0; yield break; }
                for (int i = 0; i < 4; i++) yield return null;
                var cells = Celulas(widget).ToList();
                if (n >= cells.Count) { escolha.Close(); break; }
                var cell = cells[n];
                string id = cell.DisplayingItem.id;
                total++;
                Mostrar(widget, cell);
                yield return null;
                string e = Clicar(cell.gameObject);
                for (int i = 0; i < 3; i++) yield return null;
                if (e != null || escolha.IsShown || ingredientes[0].cell.DisplayingItem?.id != id)
                {
                    falhas.Add(id + ": " + (e ?? (escolha.IsShown ? "a escolha não fechou" : "entrou " + ingredientes[0].cell.DisplayingItem?.id)));
                    if (escolha.IsShown) escolha.Close();
                    yield return null;
                }
            }
            yield return "itens " + total + ", falhas " + falhas.Count + (falhas.Count > 0 ? ": " + string.Join(" | ", falhas) : "");
            yield break;
        }

        // Dois ingredientes diferentes e já pesquisados, sem reforço (o mesmo que um jogador faria).
        var fonte = GameBalance.Me.alchemyMixSourceDefs.FirstOrDefault(m => string.IsNullOrEmpty(m.ingredient3) && !m.mixId.EndsWith("_boost")
            && m.ingredient1 != m.ingredient2 && Pesquisado(m.ingredient1) && Pesquisado(m.ingredient2));
        if (fonte == null) { yield return "nenhuma mistura com ingredientes pesquisados neste save"; yield break; }
        string[] ids = { fonte.ingredient1, fonte.ingredient2 };
        var multi = new MultiInventory(MainGame.PlayerData);
        foreach (string id in ids) multi.RemoveItemByCount(id, 9999);
        Inventory destino = MainGame.PlayerData.inventory;
        if (ONDE == "bolsa")
        {
            Item bolsa = multi.inventoryList.SelectMany(i => i.Data.Inventory).FirstOrDefault(i => i.IsBag
                && ids.All(id => new Item(id, 1).Definition.CanBeInsertedInBag(i.Definition)) && i.InventoryFillSize + 2 <= i.Definition.bagSize);
            if (bolsa == null) { yield return "nenhuma bolsa aceita " + string.Join("+", ids); yield break; }
            destino = Inventory.GetInventoryFromBag(bolsa);
        }
        else if (ONDE == "bau")
        {
            destino = multi.inventoryList.FirstOrDefault(i => i != MainGame.PlayerData.inventory && ids.All(id => i.Data.CanAddItemCountToInventory(new Item(id, 3)) >= 3));
            if (destino == null) { yield return "nenhum baú da zona aceita " + string.Join("+", ids); yield break; }
        }
        foreach (string id in ids)
            if (!destino.AddItemToInventory(new Item(id, 3))) { yield return "não coube " + id + " em " + ONDE; yield break; }
        var frascos = wgo.GetCraftableMultiInventory(excludeWorkerInventory: true);
        if (frascos.GetTotalCount("alchemy_flask") < 1) frascos.AddItem(new Item("alchemy_flask", 5));
        int f0 = frascos.GetTotalCount("alchemy_flask");

        bool secao = false;
        for (int k = 0; k < 2; k++)
        {
            string e = Clicar(ingredientes[k].cell.gameObject);
            for (int i = 0; i < 20; i++) yield return null;
            if (e != null || !escolha.IsShown) { yield return "FALHOU ao abrir a escolha " + k + ": " + (e ?? "não abriu"); yield break; }
            secao |= widget.DrawnInventories.Any(d => d.Data?.Inventory?.Data?.id == Secao);
            var cell = Celulas(widget).FirstOrDefault(c => c.DisplayingItem.id == ids[k]);
            if (cell == null) { yield return "FALHOU: " + ids[k] + " não aparece na escolha"; yield break; }
            Mostrar(widget, cell);
            yield return null;
            e = Clicar(cell.gameObject);
            for (int i = 0; i < 20; i++) yield return null;
            if (e != null || escolha.IsShown) { yield return "FALHOU ao clicar em " + ids[k] + ": " + (e ?? "a escolha não fechou"); yield break; }
        }
        var criar = Campo<LazyButton>(mesa, typeof(UIAlchemyWindow), "createBtn");
        string estado = "seção do mod=" + secao + " · " + string.Join("+", ids) + " em " + ONDE + " · mistura=" + Campo<string>(mesa, typeof(UIAlchemyWindow), "mixCraftId")
            + " · botão=" + criar.interactable + " · frascos=" + f0 + " · idioma=" + LLBase.CurrentLang;
        if (ACAO == "preparar") { yield return "pronto: " + estado; yield break; }
        string erro = criar.interactable ? Clicar(criar.gameObject) : "botão desligado";
        for (int i = 0; i < 20; i++) yield return null;
        multi = new MultiInventory(MainGame.PlayerData);
        bool ok = erro == null && !mesa.IsShown && wgo.CraftComponent.IsStarted && ids.All(id => multi.GetTotalCount(id) == 2) && frascos.GetTotalCount("alchemy_flask") == f0 - 1;
        yield return (ok ? "MISTURA OK: " : "FALHOU (" + (erro ?? "não começou") + "): ") + estado + " · iniciada=" + wgo.CraftComponent.IsStarted
            + " · restam " + string.Join(",", ids.Select(id => multi.GetTotalCount(id))) + " e " + frascos.GetTotalCount("alchemy_flask") + " frascos";
    }
}
