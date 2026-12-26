package apostudio.remote;

import java.util.Arrays;
import java.util.Collections;

/** Runs on a PC: java apostudio.remote.ApiTest <token> <id of a sound with a picture>, with a test copy of APO Studio on 127.0.0.1:8377. */
public final class ApiTest {
    static int bad = 0, all = 0;
    static void ok(boolean b, String what) { all++; if (!b) { bad++; System.out.println("FAIL " + what); } }
    public static void main(String[] a) throws Exception {
        String[][] in = { { "192.168.1.5", "192.168.1.5:8377" }, { " http://192.168.1.5:8379/ ", "192.168.1.5:8379" }, { "HTTP://10.0.0.7/x", "10.0.0.7:8377" }, { "172.31.0.1", "172.31.0.1:8377" }, { "010.0.0.1", "10.0.0.1:8377" }, { "172.32.0.1", null }, { "8.8.8.8", null }, { "https://192.168.1.5", null }, { "192.168.1.5@evil.com", null }, { "evil.com", null }, { "192.168.1", null }, { "192.168.1.256", null }, { "192.168.1.5:0", null }, { "192.168.1.5:99999", null }, { "192.168.1.5:", null }, { "192.168.1.5:99999999999", null }, { "", null }, { null, null } };
        for (String[] x : in) { String r = Api.home(x[0]); ok(x[1] == null ? r == null : x[1].equals(r), "address " + x[0] + " gave " + r); }
        String h = "127.0.0.1:8377", t = a[0]; Api.Reply l = Api.call(h, "GET", "/list", t, null, 3000); ok(l.code == 200 && l.text.contains("\"vol\""), "list"); ok(Api.call(h, "GET", "/list", null, null, 3000).code == 401, "no token"); ok(Api.call(h, "POST", "/pin", null, "000x", 3000).code == 401, "wrong PIN");
        ok(Api.call(h, "POST", "/do", t, "vol:me=23", 3000).code == 200 && Api.call(h, "GET", "/list", t, null, 3000).text.contains("\"i\":\"vol:me\",\"v\":23"), "slider"); ok(Api.call(h, "POST", "/do", t, "clip:none", 3000).code == 404, "missing sound"); byte[] pic = Api.picture(h, t, a[1]); ok(pic != null && pic.length > 8 && pic[1] == 'P', "picture of a sound"); ok(Api.picture(h, t, "none") == null && Api.picture(h, null, a[1]) == null && Api.picture(h, t, "../x") == null, "no picture, no token, bad name"); ok(l.text.contains("\"t\":\"mic\"") && l.text.contains("\"p\":"), "mic group and pictures in the list");
        long s = System.currentTimeMillis(); ok(h.equals(Api.find(Collections.singletonList("127.0.0.200"))), "finds the PC"); System.out.println("search " + (System.currentTimeMillis() - s) + " ms"); s = System.currentTimeMillis(); ok(Api.find(Collections.<String>emptyList()) == null, "no network, no PC"); System.out.println(all + " checks, " + bad + " failed"); System.exit(bad);
    }
}
