/***************************************************
Authors:        Doug Zwick
Last Updated:   November 19 2026

Description:
  Abstracts the 2D "turning" behavior that Bilby's
  eyes exhibit

Copyright 2018-2026, DigiPen Institute of Technology
***************************************************/

using System.Collections.Generic;
using System.Linq;
using UnityEngine;


public class Turner2D : MonoBehaviour
{
  private class Item
  {
    public Transform m_Tx;
    public float m_TurnAngleOffset;
    public float m_ZAngle;
    public Dictionary<SpriteRenderer, int> m_DefaultSortingOrders = new();
  }


  [SerializeField]
  private List<Transform> m_TransformsToTurn = new();
  private List<Item> m_Items = new();
  private float m_Angle;
  [SerializeField]
  // The turn angle offsets of the items made from these transforms are averaged together to
  // determine the initial value of m_Angle
  private List<Transform> m_ReferenceTransforms = new();


  void Awake()
  {
    PopulateItems();
    ComputeInitialAngle();

    
  }


  void PopulateItems()
  {
    foreach (var tx in m_TransformsToTurn)
      m_Items.Add(CreateItem(tx));
  }


  Item CreateItem(Transform tx)
  {
    var initialX = tx.localPosition.x;
    var cosine = 2 * initialX;
    var turnAngleOffset = Mathf.Acos(cosine) * Mathf.Rad2Deg;

    var spriteRenderers = tx.GetComponentsInChildren<SpriteRenderer>(includeInactive: true);

    var item = new Item
    {
      m_Tx = tx,
      m_TurnAngleOffset = turnAngleOffset,
      m_ZAngle = tx.eulerAngles.z,
    };

    foreach (var renderer in spriteRenderers)
      item.m_DefaultSortingOrders.Add(renderer, renderer.sortingOrder);

    return item;
  }


  void ComputeInitialAngle()
  {
    foreach (var referenceTransform in m_ReferenceTransforms)
      if (!m_TransformsToTurn.Contains(referenceTransform))
        Debug.LogWarning($"Reference transform {referenceTransform} no in TransformsToTurn");
    
    // Get all items
    m_Angle = m_Items
      // ...such that the TransformsToTurn list contains the item's transform
      .Where(item => m_TransformsToTurn.Contains(item.m_Tx))
      // ...and average their turn angle offsets, s'il vous plaît
      .Average(item => item.m_TurnAngleOffset);
  }
}
