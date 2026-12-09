using UnityEngine;
using UnityEngine.EventSystems;

public class JoystickController : MonoBehaviour, IDragHandler, IPointerUpHandler, IPointerDownHandler
{
    public RectTransform joystickBG;
    public RectTransform joystickHandle;

    private Vector2 inputVector;

    public Vector2 InputDirection => inputVector;

    public void OnDrag(PointerEventData eventData)
    {
        Vector2 position;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            joystickBG,
            eventData.position,
            eventData.pressEventCamera,
            out position);

        position.x = position.x / joystickBG.sizeDelta.x;
        position.y = position.y / joystickBG.sizeDelta.y;

        inputVector = new Vector2(position.x * 2, position.y * 2);

        if (inputVector.magnitude > 1)
            inputVector = inputVector.normalized;

        joystickHandle.anchoredPosition = new Vector2(
            inputVector.x * (joystickBG.sizeDelta.x / 2),
            inputVector.y * (joystickBG.sizeDelta.y / 2)
        );
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        OnDrag(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        inputVector = Vector2.zero;
        joystickHandle.anchoredPosition = Vector2.zero;
    }
}