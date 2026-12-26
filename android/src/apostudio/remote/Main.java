package apostudio.remote;

import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.res.ColorStateList;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.BitmapDrawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.text.InputType;
import android.util.LruCache;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.View;
import android.view.ViewGroup;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;
import java.io.IOException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** One screen: connect to the PC, then the soundboard and the volume sliders. */
public final class Main extends Activity {
    private static final int BG = 0xFF202020, PANEL = 0xFF2A2A2A, TEXT = 0xFFF2F2F2, MUTED = 0xFFA0A0A0, ACCENT = 0xFF4CC2FF, BTN = 0xFF484848, LINE = 0xFF5A5A5A;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ExecutorService net = Executors.newSingleThreadExecutor(), seek = Executors.newSingleThreadExecutor(); // presses never wait for a search
    private SharedPreferences keep; private String host = "", token = "", last = ""; private boolean shown, asking; private int page; private long touched; // page: 0 sounds, 1 mic, 2 volume
    private final LruCache<String, Bitmap> pics = new LruCache<>(150);
    private LinearLayout root, body; private TextView say; private ScrollView scroll;

    private interface Done { void go(Api.Reply r); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b); getWindow().setStatusBarColor(BG); getWindow().setNavigationBarColor(PANEL); keep = getSharedPreferences("remote", MODE_PRIVATE); host = keep.getString("host", ""); token = keep.getString("token", ""); page = Math.max(0, Math.min(2, keep.getInt("page", 0)));
        root = col(); root.setBackgroundColor(BG); setContentView(root); if (token.isEmpty()) connect(""); else { frame(); tell("Connecting to your PC…"); } if (b == null) link(getIntent());
    }
    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); link(i); }
    /** A link from the QR code page fills in the fields. Nothing connects without a press. */
    private void link(Intent i) {
        if (i == null || i.getData() == null || !"apostudio".equals(i.getData().getScheme())) return; String h = Api.home(i.getData().getAuthority()), code = i.getData().getFragment(); if (h == null || code == null || !code.matches("[0-9]{6}")) return; if (h.equals(host) && !token.isEmpty()) return;
        host = h; token = ""; last = ""; connect("Press Connect to use this PC."); pinBox.setText(code);
    }
    @Override protected void onResume() { super.onResume(); shown = true; ui.removeCallbacks(tick); ui.post(tick); }
    @Override protected void onPause() { shown = false; ui.removeCallbacks(tick); super.onPause(); }
    @Override protected void onDestroy() { net.shutdown(); seek.shutdownNow(); super.onDestroy(); }
    private final Runnable tick = new Runnable() { public void run() { if (!shown) return; load(); ui.postDelayed(this, 2000); } };

    // ---------- talking to the PC ----------
    private void send(final String method, final String path, final String text, final Done done) {
        final String h = host, t = token; if (net.isShutdown()) return; net.execute(new Runnable() { public void run() { Api.Reply r = null; try { r = Api.call(h, method, path, t, text, 3000); } catch (IOException e) { /* shown below */ } final Api.Reply x = r; ui.post(new Runnable() { public void run() { if (!isDestroyed() && h.equals(host)) done.go(x); } }); } });
    }
    private void load() {
        if (token.isEmpty() || asking || SystemClock.uptimeMillis() - touched < 1500) return; asking = true;
        send("GET", "/list", null, new Done() { public void go(Api.Reply r) {
            asking = false; if (token.isEmpty()) return; if (r == null) { tell("Your PC does not answer. Is APO Studio open with the phone remote on, and is this phone on the same Wi-Fi?"); return; } if (r.code == 401) { out("Type the new PIN shown on your PC."); return; }
            tell(""); if (r.code != 200 || r.text.equals(last) || SystemClock.uptimeMillis() - touched < 1500) return; last = r.text; draw();
        } });
    }
    private void press(String id) { send("POST", "/do", id, new Done() { public void go(Api.Reply r) { if (r == null) tell("Your PC does not answer."); else if (r.code == 401) out("Type the new PIN shown on your PC."); else if (r.code == 404) tell("That is no longer there."); ui.postDelayed(new Runnable() { public void run() { load(); } }, 250); } }); }
    private void out(String why) { token = ""; last = ""; keep.edit().remove("token").apply(); connect(why); }

    // ---------- connect ----------
    private EditText pinBox;
    private void connect(String why) {
        asking = false;
        root.removeAllViews(); body = null; final LinearLayout p = col(); p.setPadding(dp(20), dp(28), dp(20), dp(20)); ScrollView s = new ScrollView(this); s.setFillViewport(true); s.addView(p); root.addView(s, new LinearLayout.LayoutParams(-1, -1));
        p.addView(text("APO Studio", 24, TEXT, true)); p.addView(gap(text("On your PC, open APO Studio, then Settings, Extras, and turn on the phone remote. Both must be on the same Wi-Fi. Easiest: point your camera at the QR code there.", 15, MUTED, false), 8));
        final EditText at = box("Address, like 192.168.1.5", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI), pin = box("PIN", InputType.TYPE_CLASS_NUMBER); pinBox = pin; at.setText(host); say = text(why, 15, ACCENT, false); say.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        final Button find = button("Find my PC", false), go = button("Connect", true); p.addView(gap(find, 22)); p.addView(gap(at, 12)); p.addView(gap(pin, 12)); p.addView(gap(go, 12)); p.addView(gap(say, 14));
        find.setOnClickListener(new View.OnClickListener() { public void onClick(View v) {
            find.setEnabled(false); find.setText("Searching…"); tell(""); seek.execute(new Runnable() { public void run() { final String h = Api.find(Api.mine()); ui.post(new Runnable() { public void run() { if (isDestroyed()) return; find.setEnabled(true); find.setText("Find my PC"); if (h == null) tell("No PC found. Check that the phone remote is on, or type the address shown on your PC."); else { at.setText(h); tell("Found your PC. Now type the PIN it shows."); pin.requestFocus(); } } }); } });
        } });
        go.setOnClickListener(new View.OnClickListener() { public void onClick(View v) {
            final String h = Api.home(at.getText().toString()); final String code = pin.getText().toString().trim(); if (h == null) { tell("That is not a home network address. Type it exactly as your PC shows it."); return; } if (code.length() != 6) { tell("The PIN has 6 digits."); return; }
            host = h; go.setEnabled(false); tell("Connecting…"); send("POST", "/pin", code, new Done() { public void go(Api.Reply r) {
                go.setEnabled(true); if (r == null) tell("Your PC does not answer. Check the address and the Wi-Fi."); else if (r.code == 423) tell("Too many wrong tries. Turn the phone remote off and on again on your PC."); else if (r.code != 200 || r.text.length() != 48) tell("That PIN is not right.");
                else { token = r.text; last = ""; keep.edit().putString("host", host).putString("token", token).apply(); ((InputMethodManager) getSystemService(INPUT_METHOD_SERVICE)).hideSoftInputFromWindow(pin.getWindowToken(), 0); frame(); load(); }
            } });
        } });
        pin.setImeOptions(EditorInfo.IME_ACTION_GO); pin.setOnEditorActionListener(new TextView.OnEditorActionListener() { public boolean onEditorAction(TextView v, int a, android.view.KeyEvent e) { if (a != EditorInfo.IME_ACTION_GO) return false; go.performClick(); return true; } });
    }

    // ---------- the remote ----------
    private final Button[] tabs = new Button[3]; private LinearLayout bar;
    private void frame() {
        root.removeAllViews(); LinearLayout top = row(); top.setPadding(dp(12), dp(12), dp(12), dp(4)); String[] names = { "Sounds", "Mic", "Volume" }; for (int i = 0; i < 3; i++) { final int k = i; tabs[i] = button(names[i], false); top.addView(tabs[i], even(i == 0 ? 0 : 8)); tabs[i].setOnClickListener(new View.OnClickListener() { public void onClick(View v) { page = k; keep.edit().putInt("page", k).apply(); scroll.scrollTo(0, 0); draw(); } }); } root.addView(top);
        say = text("", 14, ACCENT, false); say.setPadding(dp(14), dp(4), dp(14), dp(4)); say.setVisibility(View.GONE); say.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); root.addView(say);
        body = col(); body.setPadding(dp(12), 0, dp(12), dp(16)); scroll = new ScrollView(this); scroll.addView(body); root.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1)); bar = row(); bar.setPadding(dp(12), dp(8), dp(12), dp(8)); bar.setBackgroundColor(PANEL); root.addView(bar);
        draw();
    }
    private void draw() {
        if (body == null) return; for (int i = 0; i < 3; i++) { paint(tabs[i], page == i); tabs[i].setSelected(page == i); } if (last.isEmpty()) return; int y = scroll.getScrollY(); body.removeAllViews(); bar.removeAllViews();
        try {
            JSONObject d = new JSONObject(last); JSONArray g = d.getJSONArray("groups"); int sounds = 0, mic = 0; for (int i = 0; i < g.length(); i++) { JSONObject x = g.getJSONObject(i); JSONArray b = x.getJSONArray("b"); if (b.length() == 0) continue; boolean clips = b.getJSONObject(0).getString("i").startsWith("clip:"); if (clips) sounds++; String t = x.optString("t"); int on = t.equals("mic") ? 1 : clips || t.equals("sounds") ? 0 : 2; if (on == 1) mic++; if (on == page) grid(x.getString("n"), b); }
            if (page == 1 && mic == 0) body.addView(gap(text("Update APO Studio on your PC to control your mic from here.", 15, MUTED, false), 16)); if (page == 0 && sounds == 0) body.addView(gap(text("No sounds yet. Add some on the Soundboard page in APO Studio.", 15, MUTED, false), 16));
            if (page == 2) { JSONArray v = d.optJSONArray("vol"); if (v == null) body.addView(gap(text("Update APO Studio on your PC to get volume sliders.", 15, MUTED, false), 16)); else { head("Volume"); for (int i = 0; i < v.length(); i++) slider(v.getJSONObject(i)); } }
            JSONArray b = d.getJSONArray("bar"); for (int i = 0; i < b.length(); i++) bar.addView(key(b.getJSONObject(i), 52), even(i == 0 ? 0 : 8));
        } catch (JSONException e) { tell("Your PC sent something this app does not know. Update both."); }
        final int back = y; scroll.post(new Runnable() { public void run() { scroll.scrollTo(0, back); } });
    }
    private void head(String s) { TextView t = text(s, 14, MUTED, true); if (android.os.Build.VERSION.SDK_INT >= 28) t.setAccessibilityHeading(true); body.addView(gap(t, 16)); }
    private void grid(String name, JSONArray b) throws JSONException {
        head(name); int across = Math.max(2, getResources().getConfiguration().screenWidthDp / 170); for (int i = 0; i < b.length(); i += across) { LinearLayout r = row(); for (int k = 0; k < across; k++) r.addView(i + k < b.length() ? key(b.getJSONObject(i + k), 62) : new View(this), even(k == 0 ? 0 : 8)); body.addView(gap(r, 8)); }
    }
    private Button key(JSONObject q, int high) throws JSONException {
        final String id = q.getString("i"); final Button b = button(q.getString("n"), q.optBoolean("on")); b.setSelected(q.optBoolean("on")); b.setMinHeight(dp(high)); b.setMaxLines(3); b.setEllipsize(android.text.TextUtils.TruncateAt.END); b.setOnClickListener(new View.OnClickListener() { public void onClick(View v) { v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); press(id); } });
        if (!q.optBoolean("on")) try { if (id.equals("panic")) fill(b, 0xFFB3261E, Color.WHITE); else if (!q.optString("c").isEmpty()) fill(b, Color.parseColor(q.getString("c")), q.optInt("k") == 1 ? Color.BLACK : Color.WHITE); } catch (IllegalArgumentException e) { /* not a color, keep the normal look */ }
        if (id.startsWith("clip:") && !q.optString("p").isEmpty()) picture(b, id.substring(5), q.getString("p")); return b;
    }
    private void picture(final Button b, final String id, final String name) {
        final String h = host, t = token, key = h + "/" + name; Bitmap had = pics.get(key); if (had != null) { show(b, had); return; } if (seek.isShutdown()) return;
        seek.execute(new Runnable() { public void run() { Bitmap m = pics.get(key); if (m == null) try { byte[] d = Api.picture(h, t, id); if (d != null) { BitmapFactory.Options o = new BitmapFactory.Options(); o.inJustDecodeBounds = true; BitmapFactory.decodeByteArray(d, 0, d.length, o); if (o.outWidth > 0 && o.outWidth <= 512 && o.outHeight <= 512) m = BitmapFactory.decodeByteArray(d, 0, d.length); } } catch (IOException e) { return; } if (m == null) return; pics.put(key, m); final Bitmap x = m; ui.post(new Runnable() { public void run() { if (!isDestroyed()) show(b, x); } }); } });
    }
    private void show(Button b, Bitmap m) { BitmapDrawable d = new BitmapDrawable(getResources(), m); int s = dp(40), w = m.getWidth(), h = m.getHeight(), big = Math.max(w, h); d.setBounds(0, 0, s * w / big, s * h / big); b.setCompoundDrawables(d, null, null, null); b.setCompoundDrawablePadding(dp(6)); }
    private void slider(JSONObject q) throws JSONException {
        final String id = q.getString("i"), name = q.getString("n"); LinearLayout h = row(); TextView n = text(name, 15, TEXT, false); final TextView v = text(q.getInt("v") + "%", 15, MUTED, false); h.addView(n, new LinearLayout.LayoutParams(0, -2, 1)); h.addView(v); body.addView(gap(h, 12));
        SeekBar s = new SeekBar(this); s.setMax(q.optInt("m", 100)); s.setProgress(q.getInt("v")); s.setContentDescription(name); s.setMinimumHeight(dp(48)); s.setPadding(dp(14), dp(12), dp(14), dp(12)); s.setProgressTintList(ColorStateList.valueOf(ACCENT)); s.setThumbTintList(ColorStateList.valueOf(ACCENT)); body.addView(s, new LinearLayout.LayoutParams(-1, dp(48)));
        s.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            int now; boolean waiting; final Runnable go = new Runnable() { public void run() { waiting = false; send("POST", "/do", id + "=" + now, new Done() { public void go(Api.Reply r) { if (r == null) tell("Your PC does not answer."); } }); } };
            public void onProgressChanged(SeekBar b, int p, boolean user) { v.setText(p + "%"); if (!user) return; touched = SystemClock.uptimeMillis(); now = p; if (!waiting) { waiting = true; ui.postDelayed(go, 90); } } // the last position is always sent
            public void onStartTrackingTouch(SeekBar b) { touched = SystemClock.uptimeMillis() + 60000; } public void onStopTrackingTouch(SeekBar b) { touched = SystemClock.uptimeMillis(); }
        });
    }

    // ---------- looks ----------
    private void tell(String s) { if (say == null) return; say.setText(s); say.setVisibility(s.isEmpty() ? View.GONE : View.VISIBLE); }
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private LinearLayout col() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.VERTICAL); return l; }
    private LinearLayout row() { return new LinearLayout(this); }
    private LinearLayout.LayoutParams even(int left) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -1, 1); p.leftMargin = dp(left); return p; }
    private View gap(View v, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = dp(top); v.setLayoutParams(p); return v; }
    private TextView text(String s, int size, int color, boolean bold) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(color); if (bold) t.setTypeface(Typeface.DEFAULT, Typeface.BOLD); return t; }
    private GradientDrawable shape(int fill, int edge) { GradientDrawable d = new GradientDrawable(); d.setColor(fill); d.setCornerRadius(dp(7)); d.setStroke(dp(1), edge); return d; }
    private void paint(Button b, boolean on) { fill(b, on ? ACCENT : BTN, on ? Color.BLACK : TEXT); if (!on) ((GradientDrawable) ((RippleDrawable) b.getBackground()).getDrawable(0)).setStroke(dp(1), LINE); }
    private void fill(Button b, int color, int words) { b.setTextColor(words); b.setBackground(new RippleDrawable(ColorStateList.valueOf(0x55FFFFFF), shape(color, color), null)); }
    private Button button(String s, boolean on) { Button b = new Button(this); b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setMinHeight(dp(50)); b.setMinimumWidth(0); b.setMinWidth(0); b.setPadding(dp(8), dp(6), dp(8), dp(6)); b.setGravity(Gravity.CENTER); b.setStateListAnimator(null); paint(b, on); return b; }
    private EditText box(String hint, int type) { EditText e = new EditText(this); e.setHint(hint); e.setHintTextColor(MUTED); e.setTextColor(TEXT); e.setTextSize(18); e.setSingleLine(); e.setInputType(type); e.setPadding(dp(12), dp(12), dp(12), dp(12)); e.setBackground(shape(PANEL, LINE)); return e; }
}
