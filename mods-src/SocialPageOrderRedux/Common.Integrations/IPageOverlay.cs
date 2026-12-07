using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Common.Integrations;

public interface IPageOverlay : IDisposable
{
	void OnActivate();

	void OnDeactivate();

	bool ReadyToClose();

	void Update(GameTime time, out bool suppressEvent);

	void PageSizeChanged(Rectangle oldSize, Rectangle newSize);

	void PopulateClickableComponents();

	void ReceiveLeftClick(int x, int y, bool playSound, out bool suppressEvent);

	void LeftClickHeld(int x, int y);

	void ReleaseLeftClick(int x, int y);

	void ReceiveRightClick(int x, int y, bool playSound, out bool suppressEvent);

	void ReceiveScrollWheelAction(int direction, out bool suppressEvent);

	void PerformHoverAction(int x, int y, out bool suppressEvent);

	void ReceiveKeyPress(Keys key, out bool suppressEvent);

	void ReceiveGamePadButton(Buttons button, out bool suppressEvent);

	void GamePadButtonHeld(Buttons button, out bool suppressEvent);

	void PreDraw(SpriteBatch batch);

	void Draw(SpriteBatch batch);
}
