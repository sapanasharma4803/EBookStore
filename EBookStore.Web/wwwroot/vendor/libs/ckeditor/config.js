/**
 * @license Copyright (c) 2003-2015, CKSource - Frederico Knabben. All rights reserved.
 * For licensing, see LICENSE.md or http://ckeditor.com/license
 */

CKEDITOR.editorConfig = function( config ) {
	// Define changes to default configuration here. For example:
	// config.language = 'fr';
	// config.uiColor = '#AADC6E';
	config.toolbarGroups = [
		{ name: 'clipboard',   groups: [ 'clipboard', 'undo' ] },
		{ name: 'editing',     groups: [ 'find', 'selection', 'spellchecker' ] },
		{ name: 'links' },
		{ name: 'insert' },
		{ name: 'forms' },
		{ name: 'tools' },
		{ name: 'document',	   groups: [ 'mode', 'document', 'doctools' ] },
		{ name: 'others' },
		'/',
		{ name: 'basicstyles', groups: [ 'basicstyles', 'cleanup' ] },
		{ name: 'paragraph',   groups: [ 'list', 'indent', 'blocks', 'align', 'bidi' ] },
		{ name: 'styles' },
		{ name: 'colors' },
		{ name: 'about' }
	];
	//config.font_names =
    //'Arial/Arial, Helvetica, sans-serif;' +
    //'Times New Roman/Times New Roman, Times, serif;' +
    //'Verdana;' +
	// '\'Roboto\', sans-serif;';

	//config.font_names = 'Arial;Times New Roman;Verdana';

	config.font_names = 'Arial/Arial, Helvetica, sans-serif;' +
    'Comic Sans MS/Comic Sans MS, cursive;' +
    'Courier New/Courier New, Courier, monospace;' +
    'Garamond/Garamond, serif;' +
    'Georgia/Georgia, serif;' +
    'Lucida Sans Unicode/Lucida Sans Unicode, Lucida Grande, sans-serif;' +
    'Tahoma/Tahoma, Geneva, sans-serif;' +
    'Times New Roman/Times New Roman, Times, serif;' +
    'Trebuchet MS/Trebuchet MS, Helvetica, sans-serif;' +
    'Verdana/Verdana, Geneva, sans-serif;' +
	'itc_officina_sansbold/"itc_officina_sansbold",Arial, Helvetica, sans-serif';

	config.allowedContent = true;
	config.removeButtons='Save,NewPage,Preview,Print,Find,Replace,SelectAll,Scayt, Strike,Styles,Form,Checkbox,Radio,TextField,Textarea,Select,Button,ImageButton,HiddenField,CreatePlaceholder,Smiley,SpecialChar,Iframe,Language';
};
