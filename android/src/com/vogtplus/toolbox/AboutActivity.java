package com.vogtplus.toolbox;

import android.app.Activity;
import android.os.Bundle;
import android.view.View;
import android.widget.Button;

/** About page common to the VoGT+ Toolbox variants. */
public class AboutActivity extends Activity {
    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        try {
            if (getActionBar() != null) getActionBar().hide();
        } catch (Throwable ignored) {
        }
        setContentView(R.layout.activity_about);
        Button back = (Button) findViewById(R.id.btnAboutBack);
        if (back != null) {
            back.setOnClickListener(new View.OnClickListener() {
                public void onClick(View v) {
                    finish();
                }
            });
        }
    }
}
